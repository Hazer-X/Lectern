using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using Lectern.Api.Features.Articles;
using Lectern.Api.Features.Export;
using Lectern.Api.Features.Highlights;
using Lectern.Api.Features.Imports;
using Lectern.Api.Features.Tags;
using Lectern.Api.Features.Tokens;
using Lectern.Api.Tests.Api;
using Lectern.Api.Tests.Data;
using Microsoft.EntityFrameworkCore;

namespace Lectern.Api.Tests.Export;

public sealed class ExportTests(MariaDbFixture database)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("=1+1", "'=1+1")]
    [InlineData("+SUM(A1:A2)", "'+SUM(A1:A2)")]
    [InlineData("-2+3", "'-2+3")]
    [InlineData("@HYPERLINK(\"http://evil\")", "\"'@HYPERLINK(\"\"http://evil\"\")\"")]
    [InlineData("\t=cmd", "'\t=cmd")]
    [InlineData("  =1+1", "'  =1+1")]
    [InlineData("Normal title", "Normal title")]
    [InlineData("Title, with \"quotes\"", "\"Title, with \"\"quotes\"\"\"")]
    [InlineData("https://example.com/a", "https://example.com/a")]
    public void CsvFormat_EscapesFormulasAndQuotesSpecialCharacters(string input, string expected) =>
        Assert.Equal(expected, CsvFormat.Cell(input));

    [Fact]
    public void MarkdownFileName_StripsPathTraversalAndUnsafeCharacters()
    {
        var name = ExportWriter.MarkdownFileName(42, "../../etc/passwd?bad=1", "https://example.com/a");
        Assert.Equal("etc-passwd-bad-1-42.md", name);
        Assert.DoesNotContain("/", name, StringComparison.Ordinal);
        Assert.DoesNotContain("\\", name, StringComparison.Ordinal);
        Assert.DoesNotContain("..", name, StringComparison.Ordinal);
    }

    [Fact]
    public void HtmlToMarkdown_ConvertsStructuredArticleMarkup()
    {
        const string html = """
            <h2>Heading</h2>
            <p>Hello <strong>bold</strong>, <em>italic</em> and <a href="https://example.com">link</a>.</p>
            <blockquote><p>A wise quote.</p></blockquote>
            <ul><li>First</li><li>Second</li></ul>
            <pre><code>let x = 1;</code></pre>
            """;

        var md = HtmlToMarkdown.Convert(html);

        Assert.Contains("## Heading", md, StringComparison.Ordinal);
        Assert.Contains("Hello **bold**, *italic* and [link](https://example.com).", md, StringComparison.Ordinal);
        Assert.Contains("> A wise quote.", md, StringComparison.Ordinal);
        Assert.Contains("- First\n- Second", md, StringComparison.Ordinal);
        Assert.Contains("```\nlet x = 1;\n```", md, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Export_RequiresCookieSession_AndValidatesFormat()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var anon = api.CreateApiClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/export?format=json")).StatusCode);

        using var alice = await api.CreateSignedInClientAsync("alice");
        var token = await ApiClient.ReadAsync<TokenEndpoints.CreatedTokenResponse>(
            await alice.PostAsync("/api/tokens", new TokenEndpoints.CreateTokenRequest("script")));
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/export?format=json", token.Token)).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await alice.GetAsync("/api/export?format=xml")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await alice.GetAsync("/api/export")).StatusCode);
    }

    [Fact]
    public async Task JsonExport_IncludesMetadataTagsHighlightsNotes_AndRoundTripsThroughImport()
    {
        await using var api = await LecternApiFactory.StartAsync(database, new Dictionary<string, string> { ["Auth:RegistrationEnabled"] = "true" });
        using var alice = await api.CreateSignedInClientAsync("alice");
        using var bob = await api.CreateSignedInClientAsync("bob");

        var aliceId = await alice.UserIdAsync();
        var savedAt1 = new DateTimeOffset(2025, 3, 10, 14, 30, 0, TimeSpan.Zero);
        var savedAt2 = new DateTimeOffset(2024, 11, 5, 9, 0, 0, TimeSpan.Zero);

        long article1Id;
        await using (var db = MariaDbFixture.CreateContext(api.ConnectionString, aliceId))
        {
            var a1 = TestData.NewFetchedArticle(aliceId, "<p>Hello highlight world.</p>", "https://example.com/one");
            a1.Title = "First Article";
            a1.SavedAt = savedAt1;
            a1.IsFavorite = true;
            var a2 = TestData.NewFetchedArticle(aliceId, "<p>Second body.</p>", "https://example.com/two");
            a2.Title = "Second Article";
            a2.SavedAt = savedAt2;
            a2.IsArchived = true;
            db.Articles.AddRange(a1, a2);
            await db.SaveChangesAsync(Ct);
            article1Id = a1.Id;

            var tag = new Tag { UserId = aliceId, Name = "systems" };
            db.Tags.Add(tag);
            await db.SaveChangesAsync(Ct);
            db.ArticleTags.Add(new ArticleTag { UserId = aliceId, ArticleId = a1.Id, TagId = tag.Id });
            await db.SaveChangesAsync(Ct);
        }

        await alice.PostAsync($"/api/articles/{article1Id}/highlights", new HighlightEndpoints.CreateHighlightRequest(
            Quote: "highlight",
            Prefix: "Hello ",
            Suffix: " world.",
            StartOffset: 6,
            EndOffset: 15,
            Color: HighlightColor.Green,
            Note: "Remember this"));

        var exportResponse = await alice.GetAsync("/api/export?format=json");
        Assert.Equal(HttpStatusCode.OK, exportResponse.StatusCode);
        Assert.Equal("no-store", exportResponse.Headers.CacheControl?.ToString());
        Assert.Equal("lectern-export.json", exportResponse.Content.Headers.ContentDisposition?.FileNameStar ?? exportResponse.Content.Headers.ContentDisposition?.FileName?.Trim('"'));

        var json = await exportResponse.Content.ReadAsStringAsync(Ct);
        using (var doc = JsonDocument.Parse(json))
        {
            var articles = doc.RootElement.GetProperty("articles");
            Assert.Equal(2, articles.GetArrayLength());
            var first = articles[0];
            Assert.Equal("https://example.com/one", first.GetProperty("url").GetString());
            var highlight = first.GetProperty("highlights")[0];
            Assert.Equal("highlight", highlight.GetProperty("quote").GetString());
            Assert.Equal("Remember this", highlight.GetProperty("note").GetString());
            Assert.Equal("Green", highlight.GetProperty("color").GetString());
        }

        // Round-trip: Bob imports Alice's JSON export and gets the same articles, dates, states and tags.
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("lectern"), "source");
        form.Add(new ByteArrayContent(Encoding.UTF8.GetBytes(json)), "file", "lectern-export.json");
        var importStart = await ApiClient.ReadAsync<ImportEndpoints.ImportJobResponse>(
            await bob.PostMultipartAsync("/api/imports", form));
        await WaitForImportAsync(bob, importStart.Id);

        var bobInbox = await ApiClient.ReadAsync<ArticleEndpoints.ArticlePage>(await bob.GetAsync("/api/articles?view=inbox"));
        var bobOne = Assert.Single(bobInbox.Items);
        Assert.Equal("https://example.com/one", bobOne.Url);
        Assert.Equal("First Article", bobOne.Title);
        Assert.Equal(savedAt1, bobOne.SavedAt);
        Assert.True(bobOne.IsFavorite);
        Assert.Equal(["systems"], bobOne.Tags.Select(t => t.Name));

        var bobArchive = await ApiClient.ReadAsync<ArticleEndpoints.ArticlePage>(await bob.GetAsync("/api/articles?view=archive"));
        var bobTwo = Assert.Single(bobArchive.Items);
        Assert.Equal("https://example.com/two", bobTwo.Url);
        Assert.Equal("Second Article", bobTwo.Title);
        Assert.Equal(savedAt2, bobTwo.SavedAt);
        Assert.True(bobTwo.IsArchived);
    }

    [Fact]
    public async Task CsvExport_EscapesFormulaInjection_AndRoundTripsThroughImport()
    {
        await using var api = await LecternApiFactory.StartAsync(database, new Dictionary<string, string> { ["Auth:RegistrationEnabled"] = "true" });
        using var alice = await api.CreateSignedInClientAsync("alice");
        using var bob = await api.CreateSignedInClientAsync("bob");

        var aliceId = await alice.UserIdAsync();
        await using (var db = MariaDbFixture.CreateContext(api.ConnectionString, aliceId))
        {
            var article = TestData.NewFetchedArticle(aliceId, "<p>Body</p>", "https://example.com/calc");
            article.Title = "=SUM(A1:A2)";
            article.SiteName = "+EvilSite";
            article.Byline = "@attacker";
            db.Articles.Add(article);
            var tag = new Tag { UserId = aliceId, Name = "-neg" };
            db.Tags.Add(tag);
            await db.SaveChangesAsync(Ct);
            db.ArticleTags.Add(new ArticleTag { UserId = aliceId, ArticleId = article.Id, TagId = tag.Id });
            await db.SaveChangesAsync(Ct);
        }

        var response = await alice.GetAsync("/api/export?format=csv");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var csv = await response.Content.ReadAsStringAsync(Ct);

        Assert.Contains("'=SUM(A1:A2)", csv, StringComparison.Ordinal);
        Assert.Contains("'+EvilSite", csv, StringComparison.Ordinal);
        Assert.Contains("'@attacker", csv, StringComparison.Ordinal);
        Assert.Contains("'-neg", csv, StringComparison.Ordinal);

        // Round-trip CSV into Bob's account.
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("lectern"), "source");
        form.Add(new ByteArrayContent(Encoding.UTF8.GetBytes(csv)), "file", "lectern-export.csv");
        var importStart = await ApiClient.ReadAsync<ImportEndpoints.ImportJobResponse>(
            await bob.PostMultipartAsync("/api/imports", form));
        await WaitForImportAsync(bob, importStart.Id);

        var bobInbox = await ApiClient.ReadAsync<ArticleEndpoints.ArticlePage>(await bob.GetAsync("/api/articles?view=inbox"));
        var imported = Assert.Single(bobInbox.Items);
        Assert.Equal("https://example.com/calc", imported.Url);
        Assert.Equal("=SUM(A1:A2)", imported.Title);
        Assert.Equal(["-neg"], imported.Tags.Select(t => t.Name));
    }

    [Fact]
    public async Task MarkdownZipExport_ContainsFrontmatterBodyAndHighlights_AndIsolatesUsers()
    {
        await using var api = await LecternApiFactory.StartAsync(database, new Dictionary<string, string> { ["Auth:RegistrationEnabled"] = "true" });
        using var alice = await api.CreateSignedInClientAsync("alice");
        using var bob = await api.CreateSignedInClientAsync("bob");

        var aliceId = await alice.UserIdAsync();
        var bobId = await bob.UserIdAsync();
        long aliceArticleId;

        await using (var db = MariaDbFixture.CreateContext(api.ConnectionString, aliceId))
        {
            var article = TestData.NewFetchedArticle(aliceId, "<h2>Section</h2><p>Read <strong>carefully</strong>.</p>", "https://example.com/md");
            article.Title = "../../Markdown Story";
            article.Byline = "Ada";
            var unfetched = TestData.NewArticle(aliceId, "https://example.com/pending");
            unfetched.Title = "Pending Only";
            db.Articles.AddRange(article, unfetched);
            var tag = new Tag { UserId = aliceId, Name = "essay" };
            db.Tags.Add(tag);
            await db.SaveChangesAsync(Ct);
            db.ArticleTags.Add(new ArticleTag { UserId = aliceId, ArticleId = article.Id, TagId = tag.Id });
            await db.SaveChangesAsync(Ct);
            aliceArticleId = article.Id;
        }

        await alice.PostAsync($"/api/articles/{aliceArticleId}/highlights", new HighlightEndpoints.CreateHighlightRequest(
            Quote: "carefully",
            Prefix: "Read ",
            Suffix: ".",
            StartOffset: 12,
            EndOffset: 21,
            Color: HighlightColor.Yellow,
            Note: "Key takeaway"));

        await using (var bobDb = MariaDbFixture.CreateContext(api.ConnectionString, bobId))
        {
            var bobArticle = TestData.NewFetchedArticle(bobId, "<p>Bob only</p>", "https://example.com/bob-secret");
            bobArticle.Title = "Bob Secret";
            bobDb.Articles.Add(bobArticle);
            await bobDb.SaveChangesAsync(Ct);
        }

        var response = await alice.GetAsync("/api/export?format=markdown");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        await using var stream = await response.Content.ReadAsStreamAsync(Ct);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        Assert.Equal(2, zip.Entries.Count);
        foreach (var e in zip.Entries)
        {
            Assert.DoesNotContain("..", e.FullName, StringComparison.Ordinal);
            Assert.DoesNotContain("/", e.FullName, StringComparison.Ordinal);
            Assert.EndsWith(".md", e.FullName, StringComparison.Ordinal);
        }

        var entry = zip.Entries.Single(e => e.FullName.StartsWith("markdown-story-", StringComparison.Ordinal));

        using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
        var markdown = await reader.ReadToEndAsync(Ct);
        Assert.Contains("url: \"https://example.com/md\"", markdown, StringComparison.Ordinal);
        Assert.Contains("- \"essay\"", markdown, StringComparison.Ordinal);
        Assert.Contains("## Section", markdown, StringComparison.Ordinal);
        Assert.Contains("Read **carefully**.", markdown, StringComparison.Ordinal);
        Assert.Contains("## Highlights", markdown, StringComparison.Ordinal);
        Assert.Contains("> carefully", markdown, StringComparison.Ordinal);
        Assert.Contains("Key takeaway", markdown, StringComparison.Ordinal);
        Assert.DoesNotContain("Bob Secret", markdown, StringComparison.Ordinal);
    }

    private static async Task WaitForImportAsync(ApiClient client, long jobId)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < deadline)
        {
            var job = await ApiClient.ReadAsync<ImportEndpoints.ImportJobResponse>(await client.GetAsync($"/api/imports/{jobId}"));
            if (job.Status is ImportStatus.Completed or ImportStatus.Failed)
            {
                Assert.Equal(ImportStatus.Completed, job.Status);
                return;
            }

            await Task.Delay(50, Ct);
        }

        throw new TimeoutException($"Import job {jobId} did not finish in time.");
    }
}
