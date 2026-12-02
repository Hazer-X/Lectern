using System.Diagnostics;
using System.Linq.Expressions;
using Lectern.Api.Data;
using Lectern.Api.Features.Auth;
using Microsoft.EntityFrameworkCore;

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

    /// <summary>Only the fields that are present change.</summary>
    public sealed record UpdateArticleRequest(bool? IsArchived, bool? IsFavorite);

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
        bool IsFavorite);

    /// <summary>One page of a list. <see cref="NextCursor"/> is null on the last page.</summary>
    public sealed record ArticlePage(IReadOnlyList<ArticleSummary> Items, string? NextCursor);

    private static readonly Expression<Func<Article, ArticleSummary>> ToSummary = a => new ArticleSummary(
        a.Id, a.Url, a.Status, a.FailureReason, a.Title, a.SiteName, a.Excerpt, a.LeadImageUrl, a.ReadingMinutes, a.SavedAt, a.IsArchived, a.IsFavorite);

    private static readonly Func<Article, ArticleSummary> ToSummaryCompiled = ToSummary.Compile();

    public static void MapArticleEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/articles");

        // The one endpoint that also accepts personal API tokens (bookmarklet, iOS Shortcut, scripts).
        group.MapPost("/", SaveAsync)
            .RequireAuthorization(AuthSetup.SaveApiPolicy)
            .RequireRateLimiting(ArticleSetup.SaveRateLimitPolicy);
        group.MapGet("/", ListAsync);
        group.MapGet("/{id:long}", GetAsync);
        group.MapPatch("/{id:long}", UpdateAsync);
        group.MapDelete("/{id:long}", DeleteAsync);
    }

    /// <summary>202 while the article waits to be fetched; 200 when the link was already saved and fetched.</summary>
    private static async Task<IResult> SaveAsync(SaveArticleRequest request, ArticleSaver saver, CancellationToken cancellationToken)
    {
        if (UrlNormalizer.Normalize(request.Url) is not { } url)
        {
            return Invalid("url", "Enter a full link starting with http:// or https://.");
        }

        var article = await saver.SaveAsync(url, cancellationToken);
        var summary = ToSummaryCompiled(article);
        return article.Status == ArticleStatus.Pending ? Results.Accepted($"/api/articles/{article.Id}", summary) : Results.Ok(summary);
    }

    /// <summary>Newest saved first, one page at a time. <paramref name="q"/> searches title, byline and body text.</summary>
    private static async Task<IResult> ListAsync(
        LecternDbContext db,
        CancellationToken cancellationToken,
        string? view = null,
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
            return Results.Ok(new ArticlePage(items, NextCursor: null));
        }

        var last = items[limit - 1];
        return Results.Ok(new ArticlePage(items[..limit], new ArticleCursor(last.SavedAt, last.Id).ToString()));
    }

    private static async Task<IResult> GetAsync(long id, LecternDbContext db, CancellationToken cancellationToken) =>
        await db.Articles.Where(a => a.Id == id).Select(ToSummary).SingleOrDefaultAsync(cancellationToken) is { } summary
            ? Results.Ok(summary)
            : Results.NotFound();

    private static async Task<IResult> UpdateAsync(
        long id, UpdateArticleRequest request, LecternDbContext db, CancellationToken cancellationToken)
    {
        if (await db.Articles.SingleOrDefaultAsync(a => a.Id == id, cancellationToken) is not { } article)
        {
            return Results.NotFound();
        }

        article.IsArchived = request.IsArchived ?? article.IsArchived;
        article.IsFavorite = request.IsFavorite ?? article.IsFavorite;
        await db.SaveChangesAsync(cancellationToken);
        return Results.Ok(ToSummaryCompiled(article));
    }

    /// <summary>Its content, tags and highlights go with it (cascading foreign keys).</summary>
    private static async Task<IResult> DeleteAsync(long id, LecternDbContext db, CancellationToken cancellationToken) =>
        await db.Articles.Where(a => a.Id == id).ExecuteDeleteAsync(cancellationToken) == 1
            ? Results.NoContent()
            : Results.NotFound();

    private static IResult Invalid(string field, string message) =>
        Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });
}
