using System.Net;
using Lectern.Api.Data;
using Lectern.Api.Features.Articles;
using Lectern.Api.Features.Auth;
using Lectern.Api.Tests.Api;
using Lectern.Api.Tests.Data;
using Microsoft.EntityFrameworkCore;
using static Lectern.Api.Features.Articles.ArticleEndpoints;

namespace Lectern.Api.Tests.Articles;

public sealed class SaveArticleTests(MariaDbFixture database)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task NewLink_IsQueuedForFetching()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");

        var response = await alice.PostAsync("/api/articles", new SaveArticleRequest("https://Example.com/post?utm_source=x#top"));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var saved = await ApiClient.ReadAsync<ArticleSummary>(response);
        Assert.Equal($"/api/articles/{saved.Id}", response.Headers.Location?.ToString());
        Assert.Equal("https://example.com/post", saved.Url);
        Assert.Equal(ArticleStatus.Pending, saved.Status);
        await using var db = await ContextForAsync(api, alice);
        var article = await db.Articles.SingleAsync(Ct);
        Assert.Equal(article.UserId, await UserIdAsync(alice));
        Assert.True(article.NextAttemptAt <= DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task SavingTheSameLinkAgain_MovesTheArticleBackToTheInbox_InsteadOfDuplicating()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");
        var first = await ApiClient.ReadAsync<ArticleSummary>(await alice.PostAsync("/api/articles", new SaveArticleRequest("https://example.com/post")));
        await using (var db = await ContextForAsync(api, alice))
        {
            await db.Articles.ExecuteUpdateAsync(a => a
                .SetProperty(x => x.Status, ArticleStatus.Ready)
                .SetProperty(x => x.IsArchived, true)
                .SetProperty(x => x.SavedAt, DateTimeOffset.UtcNow.AddDays(-30)), Ct);
        }

        var again = await alice.PostAsync("/api/articles", new SaveArticleRequest("https://example.com/post#again"));

        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        var summary = await ApiClient.ReadAsync<ArticleSummary>(again);
        Assert.Equal(first.Id, summary.Id);
        Assert.False(summary.IsArchived);
        Assert.True(summary.SavedAt > DateTimeOffset.UtcNow.AddMinutes(-1));
        await using var check = await ContextForAsync(api, alice);
        Assert.Equal(1, await check.Articles.CountAsync(Ct));
    }

    [Fact]
    public async Task SavingAFailedLinkAgain_QueuesAnotherFetch()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");
        await alice.PostAsync("/api/articles", new SaveArticleRequest("https://example.com/post"));
        await using (var db = await ContextForAsync(api, alice))
        {
            await db.Articles.ExecuteUpdateAsync(a => a
                .SetProperty(x => x.Status, ArticleStatus.Failed)
                .SetProperty(x => x.FetchAttempts, 4)
                .SetProperty(x => x.FailureReason, "Timeout"), Ct);
        }

        var again = await alice.PostAsync("/api/articles", new SaveArticleRequest("https://example.com/post"));

        Assert.Equal(HttpStatusCode.Accepted, again.StatusCode);
        await using var check = await ContextForAsync(api, alice);
        var article = await check.Articles.SingleAsync(Ct);
        Assert.Equal(ArticleStatus.Pending, article.Status);
        Assert.Equal(0, article.FetchAttempts);
        Assert.Null(article.FailureReason);
    }

    [Fact]
    public async Task ConcurrentSavesOfTheSameLink_EndUpAsOneArticle()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");

        var responses = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => alice.PostAsync("/api/articles", new SaveArticleRequest("https://example.com/race"))));

        Assert.All(responses, response => Assert.True(response.IsSuccessStatusCode, response.StatusCode.ToString()));
        await using var db = await ContextForAsync(api, alice);
        Assert.Equal(1, await db.Articles.CountAsync(Ct));
    }

    [Theory]
    [InlineData("not a link at all")]
    [InlineData("javascript:alert(1)")]
    [InlineData("ftp://example.com/file")]
    [InlineData("")]
    public async Task UnusableLinks_AreRejected(string url)
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");

        var response = await alice.PostAsync("/api/articles", new SaveArticleRequest(url));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task CookieSave_WithoutAntiforgeryToken_IsRejected()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");

        var response = await alice.PostWithoutAntiforgeryAsync("/api/articles", new SaveArticleRequest("https://example.com/post"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await using var db = await ContextForAsync(api, alice);
        Assert.Equal(0, await db.Articles.CountAsync(Ct));
    }

    [Fact]
    public async Task SignedOutSave_IsRejected()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var anonymous = api.CreateApiClient();

        var response = await anonymous.PostAsync("/api/articles", new SaveArticleRequest("https://example.com/post"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Articles_AreOnlyVisibleToTheirOwner()
    {
        await using var api = await LecternApiFactory.StartAsync(database, new() { ["Auth:RegistrationEnabled"] = "true" });
        using var alice = await api.CreateSignedInClientAsync("alice");
        using var bob = await api.CreateSignedInClientAsync("bob");
        var alicesArticle = await ApiClient.ReadAsync<ArticleSummary>(await alice.PostAsync("/api/articles", new SaveArticleRequest("https://example.com/post")));

        Assert.Equal(HttpStatusCode.OK, (await alice.GetAsync($"/api/articles/{alicesArticle.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"/api/articles/{alicesArticle.Id}")).StatusCode);

        // Bob saving the same link gets his own article, not Alice's.
        var bobsArticle = await ApiClient.ReadAsync<ArticleSummary>(await bob.PostAsync("/api/articles", new SaveArticleRequest("https://example.com/post")));
        Assert.NotEqual(alicesArticle.Id, bobsArticle.Id);
    }

    private static async Task<Guid> UserIdAsync(ApiClient client) =>
        (await ApiClient.ReadAsync<AuthEndpoints.UserResponse>(await client.GetAsync("/api/auth/me"))).Id;

    private static async Task<LecternDbContext> ContextForAsync(LecternApiFactory api, ApiClient client) =>
        MariaDbFixture.CreateContext(api.ConnectionString, await UserIdAsync(client));
}
