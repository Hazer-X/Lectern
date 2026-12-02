using System.Net;
using Lectern.Api.Features.Tokens;
using Lectern.Api.Tests.Api;
using Lectern.Api.Tests.Data;
using static Lectern.Api.Features.Articles.ArticleEndpoints;

namespace Lectern.Api.Tests.Articles;

public sealed class SaveRateLimitTests(MariaDbFixture database)
{
    [Fact]
    public async Task Saving_BeyondTheUsersLimit_Returns429WithRetryAfter()
    {
        await using var api = await StartAsync(savesPerMinute: 2);
        using var alice = await api.CreateSignedInClientAsync("alice");

        await SaveAsync(alice, "https://example.com/1");
        await SaveAsync(alice, "https://example.com/2");
        var third = await alice.PostAsync("/api/articles", new SaveArticleRequest("https://example.com/3"));

        Assert.Equal(HttpStatusCode.TooManyRequests, third.StatusCode);
        var retryAfter = third.Headers.RetryAfter?.Delta;
        Assert.NotNull(retryAfter);
        Assert.InRange(retryAfter.Value, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(30));
    }

    [Fact]
    public async Task ApiTokens_ShareTheirOwnersLimit()
    {
        await using var api = await StartAsync(savesPerMinute: 1);
        using var alice = await api.CreateSignedInClientAsync("alice");
        var token = await ApiClient.ReadAsync<TokenEndpoints.CreatedTokenResponse>(
            await alice.PostAsync("/api/tokens", new TokenEndpoints.CreateTokenRequest("phone")));
        using var script = api.CreateApiClient();

        await SaveAsync(alice, "https://example.com/1");
        var fromToken = await script.PostWithoutAntiforgeryAsync("/api/articles", new { url = "https://example.com/2" }, token.Token);

        Assert.Equal(HttpStatusCode.TooManyRequests, fromToken.StatusCode);
    }

    [Fact]
    public async Task OneUsersLimit_DoesNotAffectAnotherUser()
    {
        await using var api = await StartAsync(savesPerMinute: 1);
        using var alice = await api.CreateSignedInClientAsync("alice");
        using var bob = await api.CreateSignedInClientAsync("bob");

        await SaveAsync(alice, "https://example.com/1");
        var alicesSecond = await alice.PostAsync("/api/articles", new SaveArticleRequest("https://example.com/2"));
        var bobsFirst = await bob.PostAsync("/api/articles", new SaveArticleRequest("https://example.com/1"));

        Assert.Equal(HttpStatusCode.TooManyRequests, alicesSecond.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, bobsFirst.StatusCode);
    }

    private Task<LecternApiFactory> StartAsync(int savesPerMinute) =>
        LecternApiFactory.StartAsync(database, new()
        {
            ["Articles:SavesPerMinute"] = savesPerMinute.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["Auth:RegistrationEnabled"] = "true",
        });

    private static async Task SaveAsync(ApiClient client, string url) =>
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsync("/api/articles", new SaveArticleRequest(url))).StatusCode);
}
