using System.Linq.Expressions;
using Lectern.Api.Data;
using Lectern.Api.Features.Auth;
using Microsoft.EntityFrameworkCore;

namespace Lectern.Api.Features.Articles;

public static class ArticleEndpoints
{
    public sealed record SaveArticleRequest(string? Url);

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
        group.MapGet("/{id:long}", GetAsync);
    }

    /// <summary>202 while the article waits to be fetched; 200 when the link was already saved and fetched.</summary>
    private static async Task<IResult> SaveAsync(SaveArticleRequest request, ArticleSaver saver, CancellationToken cancellationToken)
    {
        if (UrlNormalizer.Normalize(request.Url) is not { } url)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["url"] = ["Enter a full link starting with http:// or https://."],
            });
        }

        var article = await saver.SaveAsync(url, cancellationToken);
        var summary = ToSummaryCompiled(article);
        return article.Status == ArticleStatus.Pending ? Results.Accepted($"/api/articles/{article.Id}", summary) : Results.Ok(summary);
    }

    private static async Task<IResult> GetAsync(long id, LecternDbContext db, CancellationToken cancellationToken) =>
        await db.Articles.Where(a => a.Id == id).Select(ToSummary).SingleOrDefaultAsync(cancellationToken) is { } summary
            ? Results.Ok(summary)
            : Results.NotFound();
}
