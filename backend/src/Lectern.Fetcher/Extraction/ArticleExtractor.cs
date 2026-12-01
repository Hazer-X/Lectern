using System.Text;
using System.Text.RegularExpressions;
using AngleSharp;
using AngleSharp.Html.Dom;
using SmartReader;

namespace Lectern.Fetcher.Extraction;

/// <summary>Turns a downloaded HTML page into a readable, sanitized article.</summary>
public static partial class ArticleExtractor
{
    /// <summary>Average adult silent reading speed.</summary>
    private const int WordsPerMinute = 238;

    static ArticleExtractor()
    {
        // Legacy page encodings (windows-1252, shift_jis, ...) aren't built into .NET.
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    /// <param name="charset">The Content-Type charset, if the server sent one; otherwise the page's own declaration is used.</param>
    public static async Task<ExtractionResult> ExtractAsync(ReadOnlyMemory<byte> body, string? charset, Uri pageUrl, CancellationToken cancellationToken)
    {
        // Configuration.Default has no resource loaders: nothing the page references is ever downloaded.
        using var context = BrowsingContext.New(Configuration.Default);
        using var document = await context.OpenAsync(
            response => response
                .Content(new MemoryStream(body.ToArray()))
                .Address(pageUrl)
                .Header("Content-Type", charset is null ? "text/html" : $"text/html; charset={charset}"),
            cancellationToken);
        if (document is not IHtmlDocument htmlDocument)
        {
            return new ExtractionResult.Unextractable("The page is not an HTML document.");
        }

        var canonicalUrl = PageUrls.Http(htmlDocument.QuerySelector("link[rel=canonical]")?.GetAttribute("href"), pageUrl);

        // Only the document constructor is used: SmartReader's URL-based methods would download the page themselves.
        var article = new Reader(pageUrl.AbsoluteUri, htmlDocument).GetArticle();
        if (!article.IsReadable || string.IsNullOrWhiteSpace(article.Content))
        {
            return new ExtractionResult.Unextractable("No readable article was found on the page.");
        }

        var html = ArticleSanitizer.Sanitize(ContentCleaner.Clean(article.Content, pageUrl), pageUrl);
        var text = PlainText(html);
        if (text.Length == 0)
        {
            return new ExtractionResult.Unextractable("The article has no text.");
        }

        var wordCount = Whitespace().Split(text).Length;
        return new ExtractionResult.Extracted(new ExtractedArticle(
            Title: Limit(article.Title, 512),
            Byline: Limit(BylinePrefix().Replace(article.Byline ?? article.Author ?? string.Empty, string.Empty), 256),
            SiteName: Limit(article.SiteName, 256),
            Excerpt: Limit(article.Excerpt, 1024),
            LeadImageUrl: PageUrls.Http(article.FeaturedImage, pageUrl),
            Language: Limit(article.Language, 16),
            PublishedAt: article.PublicationDate is { } published ? AsUtc(published) : null,
            CanonicalUrl: canonicalUrl,
            Html: html,
            Text: text,
            WordCount: wordCount,
            ReadingMinutes: Math.Max(1, (int)Math.Round(wordCount / (double)WordsPerMinute))));
    }

    private static string PlainText(string html)
    {
        using var document = HtmlFragment.Parse(html);
        return Whitespace().Replace(document.Body!.TextContent, " ").Trim();
    }

    /// <summary>Metadata is shown as plain text: whitespace collapsed and cut to the database column length.</summary>
    private static string? Limit(string? value, int maxLength)
    {
        var text = value is null ? string.Empty : Whitespace().Replace(value, " ").Trim();
        return text.Length == 0 ? null : text[..Math.Min(text.Length, maxLength)];
    }

    private static DateTimeOffset AsUtc(DateTime value) =>
        new(value.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(value, DateTimeKind.Utc) : value.ToUniversalTime());

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    /// <summary>"By Jane Doe" / "by: Jane Doe" → "Jane Doe".</summary>
    [GeneratedRegex(@"^\s*by\b\s*:?\s*", RegexOptions.IgnoreCase)]
    private static partial Regex BylinePrefix();
}
