using System.Diagnostics;
using System.Linq.Expressions;
using Lectern.Api.Data;
using Lectern.Api.Features.Auth;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using static Lectern.Api.ApiResults;

namespace Lectern.Api.Features.Articles;

public enum ArticleView
{
    Inbox,
    Archive,
    Favorites,
}

public static class ArticleEndpoints
{
    public const int DefaultPageSize = 30;
    public const int MaxPageSize = 100;

    public sealed record SaveArticleRequest(string? Url);

    /// <summary>Only the fields that are present change. Setting the progress also records when the article was last read.</summary>
    public sealed record UpdateArticleRequest(bool? IsArchived, bool? IsFavorite, double? ProgressPercent);

    /// <summary>An article without its body, as shown in lists and while a save is being fetched.</summary>
    public sealed record ArticleSummary(
        long Id,
        string Url,
        ArticleStatus Status,
        string? FailureReason,
        string? Title,
        string? SiteName,
        string? Excerpt,
        string? LeadImageUrl,
        int? ReadingMinutes,
        DateTimeOffset SavedAt,
        bool IsArchived,
        bool IsFavorite,
        double ProgressPercent,
        IReadOnlyList<TagRef> Tags);

    /// <summary>The sanitized body and the details only the reader shows.</summary>
    public sealed record ArticleContentResponse(
        string Html,
        string? Byline,
        DateTimeOffset? PublishedAt,
        int? WordCount,
        string? Language,
        string? CanonicalUrl);

    /// <summary>A tag on an article.</summary>
    public sealed record TagRef(long Id, string Name);

    /// <summary>One page of a list. <see cref="NextCursor"/> is null on the last page.</summary>
    public sealed record ArticlePage(IReadOnlyList<ArticleSummary> Items, string? NextCursor);

    private static readonly Expression<Func<Article, ArticleSummary>> ToSummary = a => new ArticleSummary(
        a.Id, a.Url, a.Status, a.FailureReason, a.Title, a.SiteName, a.Excerpt, a.LeadImageUrl, a.ReadingMinutes, a.SavedAt, a.IsArchived, a.IsFavorite, a.ProgressPercent,
        a.ArticleTags.OrderBy(t => t.Tag!.Name).Select(t => new TagRef(t.TagId, t.Tag!.Name)).ToList());

    /// <summary>The article as every endpoint returns it, read back from the database; null if the user has no such article.</summary>
    internal static Task<ArticleSummary?> FindSummaryAsync(LecternDbContext db, long id, CancellationToken cancellationToken) =>
        db.Articles.Where(a => a.Id == id).Select(ToSummary).SingleOrDefaultAsync(cancellationToken);

    public static void MapArticleEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/articles");

        // The one endpoint that also accepts personal API tokens (bookmarklet, iOS Shortcut, scripts).
        group.MapPost("/", SaveAsync)
            .RequireAuthorization(AuthSetup.SaveApiPolicy)
            .RequireRateLimiting(ArticleSetup.SaveRateLimitPolicy);
        group.MapGet("/", ListAsync);
        group.MapGet("/{id:long}", GetAsync);
        group.MapGet("/{id:long}/content", GetContentAsync).Produces(StatusCodes.Status304NotModified);
        group.MapPatch("/{id:long}", UpdateAsync);
        group.MapDelete("/{id:long}", DeleteAsync);
    }

    /// <summary>202 while the article waits to be fetched; 200 when the link was already saved and fetched (or failed).</summary>
    private static async Task<Results<Accepted<ArticleSummary>, Ok<ArticleSummary>, ValidationProblem>> SaveAsync(
        SaveArticleRequest request, ArticleSaver saver, LecternDbContext db, CancellationToken cancellationToken)
    {
        if (UrlNormalizer.Normalize(request.Url) is not { } url)
        {
            return Invalid("url", "Enter a full link starting with http:// or https://.");
        }

        var article = await saver.SaveAsync(url, cancellationToken);
        var summary = await FindSummaryAsync(db, article.Id, cancellationToken) ?? throw new UnreachableException();
        // The worker may already have claimed it, so Fetching also means "not ready yet".
        if (summary.Status is ArticleStatus.Pending or ArticleStatus.Fetching)
        {
            return TypedResults.Accepted($"/api/articles/{summary.Id}", summary);
        }

        return TypedResults.Ok(summary);
    }

    /// <summary>
    /// Newest saved first, one page at a time. <paramref name="tag"/> keeps articles with that tag;
    /// <paramref name="q"/> searches title, byline and body text.
    /// </summary>
    private static async Task<Results<Ok<ArticlePage>, ValidationProblem>> ListAsync(
        LecternDbContext db,
        CancellationToken cancellationToken,
        string? view = null,
        long? tag = null,
        string? q = null,
        string? cursor = null,
        int limit = DefaultPageSize)
    {
        // Parsed here rather than bound as an enum, which would be case-sensitive (?view=archive must work).
        var listView = ArticleView.Inbox;
        if (view is not null && (!Enum.TryParse(view, ignoreCase: true, out listView) || !Enum.IsDefined(listView)))
        {
            return Invalid("view", "Choose inbox, archive or favorites.");
        }

        if (limit is < 1 or > MaxPageSize)
        {
            return Invalid("limit", $"Ask for between 1 and {MaxPageSize} articles.");
        }

        if (q?.Length > FullTextQuery.MaxLength)
        {
            return Invalid("q", $"Search for at most {FullTextQuery.MaxLength} characters.");
        }

        var articles = listView switch
        {
            ArticleView.Archive => db.Articles.Where(a => a.IsArchived),
            ArticleView.Favorites => db.Articles.Where(a => a.IsFavorite),
            ArticleView.Inbox => db.Articles.Where(a => !a.IsArchived),
            _ => throw new UnreachableException(),
        };

        if (tag is { } tagId)
        {
            articles = articles.Where(a => a.ArticleTags.Any(t => t.TagId == tagId));
        }

        if (FullTextQuery.From(q) is { } match)
        {
            // Match returns a relevance score; any score above zero is a hit.
            articles = articles.Where(a => EF.Functions.Match(a.Content!.SearchText, match, MySqlMatchSearchMode.Boolean) > 0);
        }

        if (cursor is not null)
        {
            if (!ArticleCursor.TryParse(cursor, out var after))
            {
                return Invalid("cursor", "This list position is not valid. Reload the list.");
            }

            articles = articles.Where(a => a.SavedAt < after.SavedAt || (a.SavedAt == after.SavedAt && a.Id < after.Id));
        }

        // One extra row tells whether another page follows.
        var items = await articles
            .OrderByDescending(a => a.SavedAt)
            .ThenByDescending(a => a.Id)
            .Take(limit + 1)
            .Select(ToSummary)
            .ToListAsync(cancellationToken);
        if (items.Count <= limit)
        {
            return TypedResults.Ok(new ArticlePage(items, NextCursor: null));
        }

        var last = items[limit - 1];
        return TypedResults.Ok(new ArticlePage(items[..limit], new ArticleCursor(last.SavedAt, last.Id).ToString()));
    }

    private static async Task<Results<Ok<ArticleSummary>, NotFound>> GetAsync(long id, LecternDbContext db, CancellationToken cancellationToken)
    {
        if (await FindSummaryAsync(db, id, cancellationToken) is not { } summary)
        {
            return TypedResults.NotFound();
        }

        return TypedResults.Ok(summary);
    }

    /// <summary>
    /// 404 until the article is fetched. Answers carry an ETag and must be revalidated (304 when unchanged), so a
    /// cached copy is only used while it is still current.
    /// </summary>
    private static async Task<Results<Ok<ArticleContentResponse>, StatusCodeHttpResult, NotFound>> GetContentAsync(
        long id, HttpContext httpContext, LecternDbContext db, CancellationToken cancellationToken)
    {
        var content = await db.ArticleContents
            .Where(c => c.ArticleId == id)
            .Select(c => new ArticleContentResponse(
                c.Html, c.Article!.Byline, c.Article.PublishedAt, c.Article.WordCount, c.Article.Language, c.Article.CanonicalUrl))
            .SingleOrDefaultAsync(cancellationToken);
        if (content is null)
        {
            return TypedResults.NotFound();
        }

        var etag = ContentETag.For(content);
        var headers = httpContext.Response.GetTypedHeaders();
        headers.ETag = etag;
        headers.CacheControl = new() { Private = true, NoCache = true };
        if (ContentETag.Matches(httpContext.Request, etag))
        {
            return TypedResults.StatusCode(StatusCodes.Status304NotModified);
        }

        return TypedResults.Ok(content);
    }

    private static async Task<Results<Ok<ArticleSummary>, NotFound, ValidationProblem>> UpdateAsync(
        long id, UpdateArticleRequest request, LecternDbContext db, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        if (request.ProgressPercent is < 0 or > 100)
        {
            return Invalid("progressPercent", "Progress must be between 0 and 100.");
        }

        if (await db.Articles.SingleOrDefaultAsync(a => a.Id == id, cancellationToken) is not { } article)
        {
            return TypedResults.NotFound();
        }

        article.IsArchived = request.IsArchived ?? article.IsArchived;
        article.IsFavorite = request.IsFavorite ?? article.IsFavorite;
        if (request.ProgressPercent is { } progress)
        {
            article.ProgressPercent = progress;
            article.LastReadAt = timeProvider.GetUtcNow();
        }

        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(await FindSummaryAsync(db, id, cancellationToken) ?? throw new UnreachableException());
    }

    /// <summary>Its content, tags and highlights go with it (cascading foreign keys).</summary>
    private static async Task<Results<NoContent, NotFound>> DeleteAsync(long id, LecternDbContext db, CancellationToken cancellationToken)
    {
        if (await db.Articles.Where(a => a.Id == id).ExecuteDeleteAsync(cancellationToken) == 0)
        {
            return TypedResults.NotFound();
        }

        return TypedResults.NoContent();
    }
}
