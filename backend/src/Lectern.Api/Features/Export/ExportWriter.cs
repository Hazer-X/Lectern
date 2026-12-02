using System.Globalization;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Lectern.Api.Data;
using Lectern.Api.Features.Articles;
using Lectern.Api.Features.Highlights;
using Microsoft.EntityFrameworkCore;

namespace Lectern.Api.Features.Export;

/// <summary>
/// Streams the current user's library (articles, tags, highlights and notes) in JSON, CSV or Markdown ZIP format,
/// paging through the database so large libraries never load all at once.
/// </summary>
public static class ExportWriter
{
    private const int PageSize = 200;
    private const int MaxSlugLength = 60;

    public static async Task WriteJsonAsync(
        Stream output, LecternDbContext db, TimeProvider clock, CancellationToken cancellationToken)
    {
        await using var writer = new Utf8JsonWriter(output, new JsonWriterOptions { Indented = true });
        writer.WriteStartObject();
        writer.WriteNumber("version", 1);
        writer.WriteString("exportedAt", clock.GetUtcNow().ToString("O", CultureInfo.InvariantCulture));
        writer.WriteStartArray("articles");

        await foreach (var article in StreamArticlesAsync(db, includeBody: false, cancellationToken))
        {
            writer.WriteStartObject();
            writer.WriteString("url", article.Url);
            WriteOptionalString(writer, "canonicalUrl", article.CanonicalUrl);
            WriteOptionalString(writer, "title", article.Title);
            WriteOptionalString(writer, "byline", article.Byline);
            WriteOptionalString(writer, "siteName", article.SiteName);
            WriteOptionalString(writer, "excerpt", article.Excerpt);
            WriteOptionalString(writer, "leadImageUrl", article.LeadImageUrl);
            WriteOptionalInt(writer, "wordCount", article.WordCount);
            WriteOptionalInt(writer, "readingMinutes", article.ReadingMinutes);
            WriteOptionalString(writer, "language", article.Language);
            WriteOptionalDate(writer, "publishedAt", article.PublishedAt);
            writer.WriteString("savedAt", article.SavedAt.ToString("O", CultureInfo.InvariantCulture));
            writer.WriteString("status", article.Status.ToString());
            writer.WriteBoolean("isArchived", article.IsArchived);
            writer.WriteBoolean("isFavorite", article.IsFavorite);
            writer.WriteNumber("progressPercent", article.ProgressPercent);

            writer.WriteStartArray("tags");
            foreach (var tag in article.Tags)
            {
                writer.WriteStringValue(tag);
            }

            writer.WriteEndArray();

            writer.WriteStartArray("highlights");
            foreach (var highlight in article.Highlights)
            {
                writer.WriteStartObject();
                writer.WriteString("quote", highlight.Quote);
                WriteOptionalString(writer, "prefix", highlight.Prefix);
                WriteOptionalString(writer, "suffix", highlight.Suffix);
                writer.WriteNumber("startOffset", highlight.StartOffset);
                writer.WriteNumber("endOffset", highlight.EndOffset);
                writer.WriteString("color", highlight.Color.ToString());
                WriteOptionalString(writer, "note", highlight.Note);
                writer.WriteString("createdAt", highlight.CreatedAt.ToString("O", CultureInfo.InvariantCulture));
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
            await writer.FlushAsync(cancellationToken);
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
        await writer.FlushAsync(cancellationToken);
    }

    public static async Task WriteCsvAsync(Stream output, LecternDbContext db, CancellationToken cancellationToken)
    {
        await using var writer = new StreamWriter(output, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), leaveOpen: true)
        {
            NewLine = "\n",
        };
        await writer.WriteLineAsync(CsvFormat.Row(
            "url", "title", "site_name", "byline", "saved_at", "published_at",
            "archived", "favorite", "status", "word_count", "reading_minutes", "tags", "highlights"));

        await foreach (var article in StreamArticlesAsync(db, includeBody: false, cancellationToken))
        {
            var highlights = string.Join(" | ", article.Highlights.Select(h =>
                string.IsNullOrEmpty(h.Note) ? h.Quote : $"{h.Quote} ({h.Note})"));
            await writer.WriteLineAsync(CsvFormat.Row(
                article.Url,
                article.Title,
                article.SiteName,
                article.Byline,
                article.SavedAt.ToString("O", CultureInfo.InvariantCulture),
                article.PublishedAt?.ToString("O", CultureInfo.InvariantCulture),
                article.IsArchived ? "true" : "false",
                article.IsFavorite ? "true" : "false",
                article.Status.ToString(),
                article.WordCount?.ToString(CultureInfo.InvariantCulture),
                article.ReadingMinutes?.ToString(CultureInfo.InvariantCulture),
                string.Join('|', article.Tags),
                highlights));
        }

        await writer.FlushAsync(cancellationToken);
    }

    public static async Task WriteMarkdownZipAsync(Stream output, LecternDbContext db, CancellationToken cancellationToken)
    {
        await using var zip = await ZipArchive.CreateAsync(output, ZipArchiveMode.Create, leaveOpen: true, entryNameEncoding: Encoding.UTF8, cancellationToken);
        await foreach (var article in StreamArticlesAsync(db, includeBody: true, cancellationToken))
        {
            var entry = zip.CreateEntry(MarkdownFileName(article.Id, article.Title, article.Url), CompressionLevel.Fastest);
            await using var entryStream = await entry.OpenAsync(cancellationToken);
            await entryStream.WriteAsync(Encoding.UTF8.GetBytes(RenderMarkdown(article)), cancellationToken);
        }
    }

    /// <summary>Produces a safe, unique filename with no path separators or traversal segments.</summary>
    public static string MarkdownFileName(long id, string? title, string url)
    {
        var source = !string.IsNullOrWhiteSpace(title)
            ? title
            : Uri.TryCreate(url, UriKind.Absolute, out var parsed) ? parsed.Host : "article";
        var slug = new StringBuilder(MaxSlugLength);
        var previousDash = true;
        foreach (var ch in source)
        {
            if (slug.Length >= MaxSlugLength)
            {
                break;
            }

            if (char.IsAsciiLetterOrDigit(ch))
            {
                slug.Append(char.ToLowerInvariant(ch));
                previousDash = false;
            }
            else if (!previousDash)
            {
                slug.Append('-');
                previousDash = true;
            }
        }

        var cleanSlug = slug.ToString().Trim('-');
        return string.IsNullOrEmpty(cleanSlug) ? $"article-{id}.md" : $"{cleanSlug}-{id}.md";
    }

    private static string RenderMarkdown(ExportedArticle article)
    {
        var sb = new StringBuilder();
        sb.Append("---\n");
        WriteYamlField(sb, "title", article.Title ?? article.Url);
        WriteYamlField(sb, "url", article.Url);
        if (article.CanonicalUrl is not null)
        {
            WriteYamlField(sb, "canonical_url", article.CanonicalUrl);
        }

        if (article.Byline is not null)
        {
            WriteYamlField(sb, "byline", article.Byline);
        }

        if (article.SiteName is not null)
        {
            WriteYamlField(sb, "site_name", article.SiteName);
        }

        WriteYamlField(sb, "saved_at", article.SavedAt.ToString("O", CultureInfo.InvariantCulture));
        if (article.PublishedAt is { } published)
        {
            WriteYamlField(sb, "published_at", published.ToString("O", CultureInfo.InvariantCulture));
        }

        sb.Append("archived: ").Append(article.IsArchived ? "true\n" : "false\n");
        sb.Append("favorite: ").Append(article.IsFavorite ? "true\n" : "false\n");
        if (article.Tags.Count > 0)
        {
            sb.Append("tags:\n");
            foreach (var tag in article.Tags)
            {
                sb.Append("  - ").Append(YamlQuote(tag)).Append('\n');
            }
        }

        sb.Append("---\n\n");
        sb.Append("# ").Append(article.Title ?? article.Url).Append("\n\n");

        if (!string.IsNullOrWhiteSpace(article.Html))
        {
            var body = HtmlToMarkdown.Convert(article.Html);
            if (body.Length > 0)
            {
                sb.Append(body).Append("\n\n");
            }
        }

        if (article.Highlights.Count > 0)
        {
            sb.Append("## Highlights\n\n");
            foreach (var highlight in article.Highlights)
            {
                foreach (var line in highlight.Quote.ReplaceLineEndings("\n").Split('\n'))
                {
                    sb.Append("> ").Append(line).Append('\n');
                }

                if (!string.IsNullOrWhiteSpace(highlight.Note))
                {
                    sb.Append('\n').Append(highlight.Note).Append('\n');
                }

                sb.Append('\n');
            }
        }

        return sb.ToString();
    }

    private static void WriteYamlField(StringBuilder sb, string key, string value) =>
        sb.Append(key).Append(": ").Append(YamlQuote(value)).Append('\n');

    private static string YamlQuote(string value) =>
        "\"" + value
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal)
            .Replace("\r", "\\r", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal) + "\"";

    private static async IAsyncEnumerable<ExportedArticle> StreamArticlesAsync(
        LecternDbContext db, bool includeBody, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        DateTimeOffset? cursorSavedAt = null;
        long? cursorId = null;

        while (true)
        {
            IQueryable<Article> query = db.Articles.AsNoTracking();
            if (cursorSavedAt is { } afterSavedAt && cursorId is { } afterId)
            {
                query = query.Where(a => a.SavedAt < afterSavedAt || (a.SavedAt == afterSavedAt && a.Id < afterId));
            }

            var page = await query
                .OrderByDescending(a => a.SavedAt)
                .ThenByDescending(a => a.Id)
                .Take(PageSize)
                .Select(a => new
                {
                    a.Id,
                    a.Url,
                    a.CanonicalUrl,
                    a.Title,
                    a.Byline,
                    a.SiteName,
                    a.Excerpt,
                    a.LeadImageUrl,
                    a.WordCount,
                    a.ReadingMinutes,
                    a.Language,
                    a.PublishedAt,
                    a.SavedAt,
                    a.Status,
                    a.IsArchived,
                    a.IsFavorite,
                    a.ProgressPercent,
                    Html = includeBody ? a.Content!.Html : null,
                    Tags = a.ArticleTags.OrderBy(t => t.Tag!.Name).Select(t => t.Tag!.Name).ToList(),
                })
                .ToListAsync(cancellationToken);

            if (page.Count == 0)
            {
                yield break;
            }

            var ids = page.Select(a => a.Id).ToList();
            var highlights = await db.Highlights.AsNoTracking()
                .Where(h => ids.Contains(h.ArticleId))
                .OrderBy(h => h.StartOffset)
                .ThenBy(h => h.Id)
                .Select(h => new ExportedHighlight(
                    h.ArticleId, h.Quote, h.Prefix, h.Suffix, h.StartOffset, h.EndOffset, h.Color, h.Note, h.CreatedAt))
                .ToListAsync(cancellationToken);
            var highlightsByArticle = highlights.GroupBy(h => h.ArticleId).ToDictionary(g => g.Key, g => (IReadOnlyList<ExportedHighlight>)g.ToList());

            foreach (var row in page)
            {
                yield return new ExportedArticle(
                    row.Id,
                    row.Url,
                    row.CanonicalUrl,
                    row.Title,
                    row.Byline,
                    row.SiteName,
                    row.Excerpt,
                    row.LeadImageUrl,
                    row.WordCount,
                    row.ReadingMinutes,
                    row.Language,
                    row.PublishedAt,
                    row.SavedAt,
                    row.Status,
                    row.IsArchived,
                    row.IsFavorite,
                    row.ProgressPercent,
                    row.Html,
                    row.Tags,
                    highlightsByArticle.GetValueOrDefault(row.Id, []));
            }

            if (page.Count < PageSize)
            {
                yield break;
            }

            var last = page[^1];
            cursorSavedAt = last.SavedAt;
            cursorId = last.Id;
        }
    }

    private static void WriteOptionalString(Utf8JsonWriter writer, string name, string? value)
    {
        if (value is not null)
        {
            writer.WriteString(name, value);
        }
        else
        {
            writer.WriteNull(name);
        }
    }

    private static void WriteOptionalInt(Utf8JsonWriter writer, string name, int? value)
    {
        if (value is { } number)
        {
            writer.WriteNumber(name, number);
        }
        else
        {
            writer.WriteNull(name);
        }
    }

    private static void WriteOptionalDate(Utf8JsonWriter writer, string name, DateTimeOffset? value)
    {
        if (value is { } date)
        {
            writer.WriteString(name, date.ToString("O", CultureInfo.InvariantCulture));
        }
        else
        {
            writer.WriteNull(name);
        }
    }

    private sealed record ExportedArticle(
        long Id,
        string Url,
        string? CanonicalUrl,
        string? Title,
        string? Byline,
        string? SiteName,
        string? Excerpt,
        string? LeadImageUrl,
        int? WordCount,
        int? ReadingMinutes,
        string? Language,
        DateTimeOffset? PublishedAt,
        DateTimeOffset SavedAt,
        ArticleStatus Status,
        bool IsArchived,
        bool IsFavorite,
        double ProgressPercent,
        string? Html,
        IReadOnlyList<string> Tags,
        IReadOnlyList<ExportedHighlight> Highlights);

    private sealed record ExportedHighlight(
        long ArticleId,
        string Quote,
        string? Prefix,
        string? Suffix,
        int StartOffset,
        int EndOffset,
        HighlightColor Color,
        string? Note,
        DateTimeOffset CreatedAt);
}
