using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace Lectern.Api.Features.Imports;

/// <summary>
/// Parses both Pocket export formats: the newer CSV export (<c>title,url,time_added,cursor,tags,status</c>) and the
/// classic Netscape-bookmark HTML export (<c>ril_export.html</c>).
/// </summary>
public sealed class PocketImportParser : IImportParser
{
    public ImportSource Source => ImportSource.Pocket;

    public ImportParseResult Parse(Stream stream)
    {
        using var reader = ImportParsing.OpenUtf8(stream);
        var text = reader.ReadToEnd();
        var trimmed = text.TrimStart();
        if (trimmed.Length == 0)
        {
            return ImportParseResult.Fail("The Pocket export file is empty.");
        }

        return trimmed[0] == '<' ? ParseHtml(text) : ParseCsv(text);
    }

    private static ImportParseResult ParseCsv(string text)
    {
        using var reader = new StringReader(text);
        var table = CsvTable.Parse(reader);
        if (table is null || !table.HasColumn("url"))
        {
            return ImportParseResult.Fail("This does not look like a Pocket CSV export (missing a 'url' column).");
        }

        var items = new List<ImportedArticle>(table.Rows.Count);
        foreach (var row in table.Rows)
        {
            var url = table.Get(row, "url")?.Trim();
            if (string.IsNullOrEmpty(url))
            {
                continue;
            }

            var status = table.Get(row, "status")?.Trim();
            var isArchived = string.Equals(status, "archive", StringComparison.OrdinalIgnoreCase);
            var isFavorite = ImportParsing.ParseFlag(table.Get(row, "favorite"));
            var tags = ImportParsing.SplitTags(table.Get(row, "tags"), '|');
            items.Add(new ImportedArticle(
                url,
                ImportParsing.NullIfBlank(table.Get(row, "title")),
                ImportParsing.ParseUnixSeconds(table.Get(row, "time_added")),
                isArchived,
                isFavorite,
                tags));
        }

        return ImportParseResult.Ok(items);
    }

    private static ImportParseResult ParseHtml(string html)
    {
        var document = new HtmlParser().ParseDocument(html);
        var items = new List<ImportedArticle>();
        var archived = false;

        foreach (var element in document.QuerySelectorAll("h1, a[href]"))
        {
            if (element.TagName.Equals("H1", StringComparison.OrdinalIgnoreCase))
            {
                var heading = element.TextContent.Trim();
                archived = heading.Contains("archive", StringComparison.OrdinalIgnoreCase);
                continue;
            }

            var href = element.GetAttribute("href")?.Trim();
            if (string.IsNullOrEmpty(href))
            {
                continue;
            }

            var title = ImportParsing.NullIfBlank(element.TextContent);
            var savedAt = ImportParsing.ParseUnixSeconds(element.GetAttribute("time_added"));
            var tags = ImportParsing.SplitTags(element.GetAttribute("tags"), ',');
            items.Add(new ImportedArticle(href, title, savedAt, archived, IsFavorite: false, tags));
        }

        return items.Count == 0
            ? ImportParseResult.Fail("No links were found in this Pocket HTML export.")
            : ImportParseResult.Ok(items);
    }
}
