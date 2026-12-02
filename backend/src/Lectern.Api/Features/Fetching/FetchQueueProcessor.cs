using Grpc.Core;
using Lectern.Api.Data;
using Lectern.Api.Features.Articles;
using Lectern.Contracts.Fetcher;
using Microsoft.EntityFrameworkCore;
using FetcherClient = Lectern.Contracts.Fetcher.Fetcher.FetcherClient;

namespace Lectern.Api.Features.Fetching;

/// <summary>One fetch attempt for an article, held under a lease until its outcome is recorded.</summary>
public sealed record FetchClaim(long ArticleId, string Url, int Attempt);

/// <summary>
/// The fetch queue is the Articles table: Pending rows whose NextAttemptAt has passed are due. Claiming marks a row
/// Fetching with a lease in NextAttemptAt and commits, so the gRPC call runs outside any transaction and a crashed
/// worker's rows become due again when the lease runs out. The queue serves every user, so its queries skip the
/// user isolation filter.
/// </summary>
public sealed partial class FetchQueueProcessor(
    LecternDbContext db, FetcherClient fetcher, TimeProvider clock, ILogger<FetchQueueProcessor> logger)
{
    /// <summary>Longer than <see cref="CallTimeout"/> plus the database write, so a live claim never expires.</summary>
    public static readonly TimeSpan Lease = TimeSpan.FromMinutes(2);

    public static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(30);

    /// <summary>How long an article waits while the Fetcher itself is down. Such waits don't use up attempts.</summary>
    public static readonly TimeSpan FetcherDownDelay = TimeSpan.FromMinutes(1);

    /// <summary>The waits before the second, third and fourth attempt. A transient error after that fails the article.</summary>
    public static readonly IReadOnlyList<TimeSpan> RetryDelays = [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(10), TimeSpan.FromHours(1)];

    public static int MaxAttempts => RetryDelays.Count + 1;

    private static readonly string[] IgnoredFilters = [LecternDbContext.UserIsolationFilter];

    /// <summary>Claims up to <paramref name="max"/> due articles; rows another worker holds are skipped, not waited for.</summary>
    public async Task<IReadOnlyList<FetchClaim>> ClaimAsync(int max, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        // Status is stored as the enum name.
        var pending = nameof(ArticleStatus.Pending);
        var fetching = nameof(ArticleStatus.Fetching);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var due = await db.Articles
            .FromSql($"""
                SELECT * FROM Articles
                WHERE Status IN ({pending}, {fetching}) AND NextAttemptAt <= {now.UtcDateTime}
                ORDER BY NextAttemptAt
                LIMIT {max}
                FOR UPDATE SKIP LOCKED
                """)
            .IgnoreQueryFilters(IgnoredFilters)
            .ToListAsync(cancellationToken);

        var claims = new List<FetchClaim>(due.Count);
        foreach (var article in due)
        {
            // A lease that ran out on the last attempt means recording the outcome itself keeps failing.
            if (article.FetchAttempts >= MaxAttempts)
            {
                Fail(article, "Lectern could not finish fetching this page.");
                continue;
            }

            article.Status = ArticleStatus.Fetching;
            article.FetchAttempts++;
            article.NextAttemptAt = now + Lease;
            claims.Add(new FetchClaim(article.Id, article.Url, article.FetchAttempts));
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return claims;
    }

    /// <summary>Asks the Fetcher for the article and records the outcome.</summary>
    public async Task FetchAsync(FetchClaim claim, CancellationToken cancellationToken)
    {
        FetchResponse response;
        try
        {
            // gRPC deadlines are wall-clock time, so not the injected clock.
            response = await fetcher.FetchAsync(
                new FetchRequest { Url = claim.Url }, deadline: DateTime.UtcNow.Add(CallTimeout), cancellationToken: cancellationToken);
        }
        catch (RpcException error) when (error.StatusCode == StatusCode.Unavailable)
        {
            LogFetcherUnavailable(claim.ArticleId);
            await RecordAsync(claim, article =>
            {
                article.Status = ArticleStatus.Pending;
                article.FetchAttempts--;
                article.NextAttemptAt = clock.GetUtcNow() + FetcherDownDelay;
            }, cancellationToken);
            return;
        }
        catch (RpcException error) when (!cancellationToken.IsCancellationRequested)
        {
            LogFetcherCallFailed(error, claim.ArticleId, error.StatusCode);
            var reason = error.StatusCode == StatusCode.DeadlineExceeded
                ? "The page took too long to fetch."
                : "The Fetcher could not process this page.";
            await RecordAsync(claim, article => RecordError(article, claim, transient: true, reason), cancellationToken);
            return;
        }

        await RecordAsync(claim, article => Apply(article, claim, response), cancellationToken);
    }

    /// <summary>Applies <paramref name="change"/> in one SaveChanges, unless the article was deleted or re-claimed meanwhile.</summary>
    private async Task RecordAsync(FetchClaim claim, Action<Article> change, CancellationToken cancellationToken)
    {
        var article = await db.Articles
            .IgnoreQueryFilters(IgnoredFilters)
            .Include(a => a.Content)
            .SingleOrDefaultAsync(a => a.Id == claim.ArticleId, cancellationToken);
        if (article is null || article.Status != ArticleStatus.Fetching || article.FetchAttempts != claim.Attempt)
        {
            return;
        }

        change(article);
        await db.SaveChangesAsync(cancellationToken);
    }

    private void Apply(Article article, FetchClaim claim, FetchResponse response)
    {
        switch (response.ResultCase)
        {
            case FetchResponse.ResultOneofCase.Article:
                Store(article, response.Article);
                break;
            case FetchResponse.ResultOneofCase.Error:
                RecordError(article, claim, response.Error.Transient, response.Error.Message);
                break;
            default:
                Fail(article, "The Fetcher sent an empty answer.");
                break;
        }
    }

    /// <summary>A transient error is retried after the next delay while attempts remain; anything else fails the article.</summary>
    private void RecordError(Article article, FetchClaim claim, bool transient, string reason)
    {
        if (!transient || claim.Attempt >= MaxAttempts)
        {
            Fail(article, reason);
            return;
        }

        article.Status = ArticleStatus.Pending;
        article.FailureReason = Cut(reason, ArticleLimits.FailureReason);
        article.NextAttemptAt = clock.GetUtcNow() + RetryDelays[claim.Attempt - 1];
    }

    private static void Store(Article article, FetchedArticle fetched)
    {
        article.Status = ArticleStatus.Ready;
        article.FailureReason = null;
        article.NextAttemptAt = null;
        article.CanonicalUrl = UrlOrNull(fetched.HasCanonicalUrl ? fetched.CanonicalUrl : fetched.FinalUrl);
        article.Title = fetched.HasTitle ? Cut(fetched.Title, ArticleLimits.Title) : null;
        article.Byline = fetched.HasByline ? Cut(fetched.Byline, ArticleLimits.Byline) : null;
        article.SiteName = fetched.HasSiteName ? Cut(fetched.SiteName, ArticleLimits.SiteName) : null;
        article.Excerpt = fetched.HasExcerpt ? Cut(fetched.Excerpt, ArticleLimits.Excerpt) : null;
        article.LeadImageUrl = fetched.HasLeadImageUrl ? UrlOrNull(fetched.LeadImageUrl) : null;
        article.Language = fetched.HasLanguage ? Cut(fetched.Language, ArticleLimits.Language) : null;
        article.PublishedAt = fetched.PublishedAt?.ToDateTimeOffset();
        article.WordCount = fetched.WordCount;
        article.ReadingMinutes = fetched.ReadingMinutes;

        var searchText = string.Join('\n', new[] { article.Title, article.Byline, fetched.Text }.Where(part => !string.IsNullOrEmpty(part)));
        if (article.Content is { } content)
        {
            content.Html = fetched.Html;
            content.SearchText = searchText;
        }
        else
        {
            article.Content = new ArticleContent { UserId = article.UserId, Html = fetched.Html, SearchText = searchText };
        }
    }

    private static void Fail(Article article, string reason)
    {
        article.Status = ArticleStatus.Failed;
        article.FailureReason = Cut(reason, ArticleLimits.FailureReason);
        article.NextAttemptAt = null;
    }

    /// <summary>A shortened URL would point somewhere else, so one that doesn't fit is dropped instead.</summary>
    private static string? UrlOrNull(string url) => url.Length is > 0 and <= ArticleLimits.Url ? url : null;

    /// <summary>Cuts to <paramref name="max"/> UTF-16 units without splitting a surrogate pair.</summary>
    private static string Cut(string text, int max) =>
        text.Length <= max ? text : text[..(char.IsHighSurrogate(text[max - 1]) ? max - 1 : max)];

    [LoggerMessage(Level = LogLevel.Warning, Message = "The Fetcher is unavailable; article {ArticleId} will wait for it.")]
    private partial void LogFetcherUnavailable(long articleId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The Fetcher call for article {ArticleId} failed with {StatusCode}.")]
    private partial void LogFetcherCallFailed(Exception error, long articleId, StatusCode statusCode);
}
