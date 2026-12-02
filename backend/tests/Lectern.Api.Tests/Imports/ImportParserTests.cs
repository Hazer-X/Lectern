using System.IO.Compression;
using System.Text;
using Lectern.Api.Features.Imports;

namespace Lectern.Api.Tests.Imports;

public sealed class ImportParserTests
{
    [Fact]
    public void PocketCsv_ParsesMetadataTagsAndArchiveStatus()
    {
        const string csv = """"
            title,url,time_added,cursor,tags,status
            "Hello, ""World""",https://example.com/hello,1700000000,c1,rust|systems,unread
            Old Read,https://example.com/old,1600000000,c2,history,archive
            """";

        var result = new PocketImportParser().Parse(Utf8Stream(csv));

        Assert.Null(result.Error);
        var items = Assert.IsAssignableFrom<IReadOnlyList<ImportedArticle>>(result.Items);
        Assert.Equal(2, items.Count);

        Assert.Equal("https://example.com/hello", items[0].Url);
        Assert.Equal("Hello, \"World\"", items[0].Title);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1700000000), items[0].SavedAt);
        Assert.False(items[0].IsArchived);
        Assert.Equal(["rust", "systems"], items[0].Tags);

        Assert.Equal("https://example.com/old", items[1].Url);
        Assert.True(items[1].IsArchived);
        Assert.Equal(["history"], items[1].Tags);
    }

    [Fact]
    public void PocketHtml_ParsesUnreadAndReadArchiveSections()
    {
        const string html = """
            <!DOCTYPE html>
            <html>
            <head><meta charset="utf-8"><title>Pocket Export</title></head>
            <body>
            <h1>Unread</h1>
            <ul>
              <li><a href="https://example.com/inbox" time_added="1700000100" tags="tech,web">Inbox Post</a></li>
            </ul>
            <h1>Read Archive</h1>
            <ul>
              <li><a href="https://example.com/archived" time_added="1690000000" tags="books">Archived Post</a></li>
            </ul>
            </body>
            </html>
            """;

        var result = new PocketImportParser().Parse(Utf8Stream(html));

        Assert.Null(result.Error);
        var items = result.Items!;
        Assert.Equal(2, items.Count);

        Assert.Equal("https://example.com/inbox", items[0].Url);
        Assert.Equal("Inbox Post", items[0].Title);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1700000100), items[0].SavedAt);
        Assert.False(items[0].IsArchived);
        Assert.Equal(["tech", "web"], items[0].Tags);

        Assert.Equal("https://example.com/archived", items[1].Url);
        Assert.True(items[1].IsArchived);
        Assert.Equal(["books"], items[1].Tags);
    }

    [Fact]
    public void InstapaperCsv_MapsFoldersAndParsesJsonAndCommaTags()
    {
        const string csv = """
            URL,Title,Selection,Folder,Timestamp,Tags
            https://example.com/a,Unread One,,Unread,1700000000,"[""rust"",""async""]"
            https://example.com/b,Done Two,,Archive,1650000000,"reading,long"
            https://example.com/c,Starred Three,,Starred,1680000000,
            https://example.com/d,Folder Four,,Deep Work,1690000000,
            """;

        var result = new InstapaperImportParser().Parse(Utf8Stream(csv));

        Assert.Null(result.Error);
        var items = result.Items!;
        Assert.Equal(4, items.Count);

        Assert.False(items[0].IsArchived);
        Assert.False(items[0].IsFavorite);
        Assert.Equal(["rust", "async"], items[0].Tags);

        Assert.True(items[1].IsArchived);
        Assert.Equal(["reading", "long"], items[1].Tags);

        Assert.False(items[2].IsArchived);
        Assert.True(items[2].IsFavorite);

        Assert.False(items[3].IsArchived);
        Assert.Equal(["Deep Work"], items[3].Tags);
    }

    [Fact]
    public void OmnivoreZip_ReadsMultipleMetadataFilesAndBothLabelShapes()
    {
        using var zipStream = new MemoryStream();
        using (var zip = new ZipArchive(zipStream, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteZipEntry(zip, "metadata_0_to_1.json", """
                [
                  {
                    "url": "https://example.com/omni-1",
                    "title": "Omni Active",
                    "savedAt": "2024-05-12T10:30:00Z",
                    "state": "ACTIVE",
                    "labels": ["tech", "ai"]
                  }
                ]
                """);
            WriteZipEntry(zip, "metadata_1_to_2.json", """
                [
                  {
                    "url": "https://example.com/omni-2",
                    "title": "Omni Archived",
                    "savedAt": "2024-04-01T08:00:00Z",
                    "state": "ARCHIVED",
                    "starred": true,
                    "labels": [{ "name": "reading" }]
                  }
                ]
                """);
            WriteZipEntry(zip, "__MACOSX/._metadata_0_to_1.json", "not json");
        }

        zipStream.Position = 0;
        var result = new OmnivoreImportParser().Parse(zipStream);

        Assert.Null(result.Error);
        var items = result.Items!;
        Assert.Equal(2, items.Count);
        Assert.Equal("https://example.com/omni-1", items[0].Url);
        Assert.False(items[0].IsArchived);
        Assert.Equal(["tech", "ai"], items[0].Tags);

        Assert.Equal("https://example.com/omni-2", items[1].Url);
        Assert.True(items[1].IsArchived);
        Assert.True(items[1].IsFavorite);
        Assert.Equal(["reading"], items[1].Tags);
    }

    [Fact]
    public void OmnivoreJson_ParsesSingleExtractedMetadataFile()
    {
        const string json = """
            [{ "url": "https://example.com/single", "title": "Single", "savedAt": "2025-01-15T12:00:00Z", "isArchived": true, "labels": ["notes"] }]
            """;

        var result = new OmnivoreImportParser().Parse(Utf8Stream(json));

        Assert.Null(result.Error);
        var item = Assert.Single(result.Items!);
        Assert.Equal("https://example.com/single", item.Url);
        Assert.True(item.IsArchived);
        Assert.Equal(["notes"], item.Tags);
    }

    [Fact]
    public void OmnivoreZip_RejectsZipExceedingDecompressedSizeCap()
    {
        using var zipStream = new MemoryStream();
        using (var zip = new ZipArchive(zipStream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = zip.CreateEntry("metadata_0.json", CompressionLevel.SmallestSize);
            using var stream = entry.Open();
            var chunk = new byte[1024 * 1024];
            Array.Fill(chunk, (byte)' ');
            for (var i = 0; i < 52; i++)
            {
                stream.Write(chunk, 0, chunk.Length);
            }
        }

        zipStream.Position = 0;
        var result = new OmnivoreImportParser().Parse(zipStream);

        Assert.Null(result.Items);
        Assert.NotNull(result.Error);
    }

    [Fact]
    public void UrlList_SkipsBlankLinesAndComments()
    {
        const string text = """
            # My links

            https://example.com/one
            example.com/two
            """;

        var result = new UrlListImportParser().Parse(Utf8Stream(text));

        Assert.Null(result.Error);
        Assert.Equal(["https://example.com/one", "example.com/two"], result.Items!.Select(i => i.Url));
    }

    [Fact]
    public void InvalidOrEmptyFiles_ReturnErrorsWithoutThrowing()
    {
        Assert.NotNull(new PocketImportParser().Parse(Utf8Stream("")).Error);
        Assert.NotNull(new PocketImportParser().Parse(Utf8Stream("col1,col2\n1,2")).Error);
        Assert.NotNull(new InstapaperImportParser().Parse(Utf8Stream("foo,bar\n1,2")).Error);
        Assert.NotNull(new OmnivoreImportParser().Parse(Utf8Stream("{not json")).Error);
        Assert.NotNull(new UrlListImportParser().Parse(Utf8Stream("# only comments\n\n")).Error);
        Assert.NotNull(new LecternImportParser().Parse(Utf8Stream("{\"version\":1}")).Error);
    }

    private static MemoryStream Utf8Stream(string text) => new(Encoding.UTF8.GetBytes(text));

    private static void WriteZipEntry(ZipArchive zip, string name, string content)
    {
        var entry = zip.CreateEntry(name);
        using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
        writer.Write(content);
    }
}
