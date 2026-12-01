namespace Lectern.Fetcher.Extraction;

/// <summary>A cleaned article. Text fields are plain text, cut to the Api's column lengths; URLs are absolute http(s).</summary>
public sealed record ExtractedArticle(
    string? Title,
    string? Byline,
    string? SiteName,
    string? Excerpt,
    string? LeadImageUrl,
    string? Language,
    DateTimeOffset? PublishedAt,
    string? CanonicalUrl,
    string Html,
    string Text,
    int WordCount,
    int ReadingMinutes);

public abstract record ExtractionResult
{
    public sealed record Extracted(ExtractedArticle Article) : ExtractionResult;

    public sealed record Unextractable(string Message) : ExtractionResult;
}
