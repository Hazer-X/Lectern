using Microsoft.Extensions.Options;

namespace Lectern.Api.Features.Fetching;

/// <summary>Claims due articles and fetches them, a batch at a time, each fetch in its own scope (DbContext).</summary>
public sealed partial class FetchQueueWorker(
    IServiceScopeFactory scopes, FetchQueueSignal signal, IOptions<FetchQueueOptions> options, ILogger<FetchQueueWorker> logger)
    : BackgroundService
{
    /// <summary>Catches retries that come due and articles saved by another instance.</summary>
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            return;
        }

        var parallelism = options.Value.Parallelism;
        var parallelOptions = new ParallelOptions { MaxDegreeOfParallelism = parallelism, CancellationToken = stoppingToken };
        while (!stoppingToken.IsCancellationRequested)
        {
            var claims = await ClaimAsync(parallelism, stoppingToken);
            await Parallel.ForEachAsync(claims, parallelOptions, FetchAsync);

            // A full batch suggests more are due; otherwise rest until a save or the next poll.
            if (claims.Count < parallelism)
            {
                await signal.WaitAsync(PollInterval, stoppingToken);
            }
        }
    }

    private async Task<IReadOnlyList<FetchClaim>> ClaimAsync(int max, CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<FetchQueueProcessor>().ClaimAsync(max, stoppingToken);
        }
        catch (Exception error) when (!stoppingToken.IsCancellationRequested)
        {
            // Usually the database is down. An exception escaping a BackgroundService would stop the whole app.
            LogClaimFailed(error);
            return [];
        }
    }

    private async ValueTask FetchAsync(FetchClaim claim, CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<FetchQueueProcessor>().FetchAsync(claim, stoppingToken);
        }
        catch (Exception error) when (!stoppingToken.IsCancellationRequested)
        {
            // The claim's lease runs out and the article is retried, up to the attempt limit.
            LogFetchFailed(error, claim.ArticleId);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Claiming articles to fetch failed.")]
    private partial void LogClaimFailed(Exception error);

    [LoggerMessage(Level = LogLevel.Error, Message = "Fetching article {ArticleId} failed.")]
    private partial void LogFetchFailed(Exception error, long articleId);
}
