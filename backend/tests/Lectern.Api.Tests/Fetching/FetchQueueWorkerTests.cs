using System.Net;
using Lectern.Api.Features.Articles;
using Lectern.Api.Tests.Api;
using Lectern.Api.Tests.Data;
using Microsoft.Extensions.DependencyInjection;
using static Lectern.Api.Features.Articles.ArticleEndpoints;
using FetcherClient = Lectern.Contracts.Fetcher.Fetcher.FetcherClient;

namespace Lectern.Api.Tests.Fetching;

public sealed class FetchQueueWorkerTests(MariaDbFixture database)
{
    [Fact]
    public async Task SavedLink_IsFetchedInTheBackground_AndBecomesReady()
    {
        var fetcher = FakeFetcher.Answering(FakeFetcher.Article("Fetched title"));
        await using var api = await LecternApiFactory.StartAsync(
            database,
            new() { ["FetchQueue:Enabled"] = "true" },
            services => services.AddTransient<FetcherClient>(_ => fetcher));
        using var alice = await api.CreateSignedInClientAsync("alice");

        var saved = await alice.PostAsync("/api/articles", new SaveArticleRequest("https://example.com/post"));
        Assert.Equal(HttpStatusCode.Accepted, saved.StatusCode);
        var location = saved.Headers.Location?.ToString() ?? throw new InvalidOperationException("No Location header.");

        var summary = await WaitUntilAsync(alice, location, s => s.Status == ArticleStatus.Ready);
        Assert.Equal(ArticleStatus.Ready, summary.Status);
        Assert.Equal("Fetched title", summary.Title);
        Assert.Equal(["https://example.com/post"], fetcher.RequestedUrls);
    }

    private static async Task<ArticleSummary> WaitUntilAsync(ApiClient client, string path, Func<ArticleSummary, bool> condition)
    {
        // The save wakes the worker at once; the deadline only bounds a broken run.
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (true)
        {
            var summary = await ApiClient.ReadAsync<ArticleSummary>(await client.GetAsync(path));
            if (condition(summary) || DateTime.UtcNow > deadline)
            {
                return summary;
            }

            await Task.Delay(100, TestContext.Current.CancellationToken);
        }
    }
}
