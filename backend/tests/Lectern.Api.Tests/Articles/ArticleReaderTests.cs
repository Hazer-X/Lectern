using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Lectern.Api.Features.Articles;
using Lectern.Api.Tests.Api;
using Lectern.Api.Tests.Data;
using Microsoft.EntityFrameworkCore;
using static Lectern.Api.Features.Articles.ArticleEndpoints;

namespace Lectern.Api.Tests.Articles;

/// <summary>What the reader needs: the article's content, and saving how far it was read.</summary>
public sealed class ArticleReaderTests(MariaDbFixture database)
{
    private static readonly DateTimeOffset Published = new(2026, 10, 3, 8, 30, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Content_ReturnsTheBodyAndTheReaderDetails()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");
        var id = await AddFetchedAsync(api, await alice.UserIdAsync(), "<p>Hello, reader.</p>");

        var content = await ApiClient.ReadAsync<ArticleContentResponse>(await alice.GetAsync($"/api/articles/{id}/content"));

        Assert.Equal(
            new ArticleContentResponse("<p>Hello, reader.</p>", "Ada", Published, 3, "en", "https://example.com/canonical"),
            content);
    }

    [Fact]
    public async Task Content_Returns404UntilTheArticleIsFetched()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");
        var saved = await ApiClient.ReadAsync<ArticleSummary>(await alice.PostAsync("/api/articles", new SaveArticleRequest("https://example.com/later")));

        Assert.Equal(HttpStatusCode.NotFound, (await alice.GetAsync($"/api/articles/{saved.Id}/content")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await alice.GetAsync("/api/articles/999999/content")).StatusCode);
    }

    [Fact]
    public async Task Content_MustBeRevalidated_AndAnswers304WhileUnchanged()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");
        var user = await alice.UserIdAsync();
        var id = await AddFetchedAsync(api, user, "<p>First version.</p>");

        var first = await alice.GetAsync($"/api/articles/{id}/content");
        var etag = first.Headers.ETag ?? throw new InvalidOperationException("No ETag.");
        var unchanged = await GetIfNoneMatchAsync(alice, id, etag);
        await using (var db = MariaDbFixture.CreateContext(api.ConnectionString, user))
        {
            await db.ArticleContents.ExecuteUpdateAsync(set => set.SetProperty(c => c.Html, "<p>Second version.</p>"), Ct);
        }

        var changed = await GetIfNoneMatchAsync(alice, id, etag);

        Assert.True(first.Headers.CacheControl is { Private: true, NoCache: true });
        Assert.Equal(HttpStatusCode.NotModified, unchanged.StatusCode);
        Assert.Equal(etag, unchanged.Headers.ETag);
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        Assert.NotEqual(etag, changed.Headers.ETag);
        Assert.Equal("<p>Second version.</p>", (await ApiClient.ReadAsync<ArticleContentResponse>(changed)).Html);
    }

    [Fact]
    public async Task Progress_IsSavedWithTheTimeOfReading()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");
        var user = await alice.UserIdAsync();
        var id = await AddFetchedAsync(api, user, "<p>Text.</p>");
        var before = DateTimeOffset.UtcNow.AddSeconds(-1);

        var updated = await ApiClient.ReadAsync<ArticleSummary>(
            await alice.PatchAsync($"/api/articles/{id}", new UpdateArticleRequest(IsArchived: null, IsFavorite: null, ProgressPercent: 42.5)));

        Assert.Equal(42.5, updated.ProgressPercent);
        Assert.False(updated.IsArchived);
        Assert.Equal(42.5, Assert.Single((await ApiClient.ReadAsync<ArticlePage>(await alice.GetAsync("/api/articles"))).Items).ProgressPercent);
        await using var db = MariaDbFixture.CreateContext(api.ConnectionString, user);
        Assert.True((await db.Articles.SingleAsync(Ct)).LastReadAt >= before);
    }

    [Fact]
    public async Task ChangingOtherFields_LeavesTheProgressAndReadTimeAlone()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");
        var user = await alice.UserIdAsync();
        var id = await AddFetchedAsync(api, user, "<p>Text.</p>");
        await alice.PatchAsync($"/api/articles/{id}", new UpdateArticleRequest(IsArchived: null, IsFavorite: null, ProgressPercent: 80));
        await using var db = MariaDbFixture.CreateContext(api.ConnectionString, user);
        var readAt = (await db.Articles.AsNoTracking().SingleAsync(Ct)).LastReadAt;

        var archived = await ApiClient.ReadAsync<ArticleSummary>(
            await alice.PatchAsync($"/api/articles/{id}", new UpdateArticleRequest(IsArchived: true, IsFavorite: null, ProgressPercent: null)));

        Assert.Equal(80, archived.ProgressPercent);
        Assert.Equal(readAt, (await db.Articles.AsNoTracking().SingleAsync(Ct)).LastReadAt);
    }

    [Theory]
    [InlineData("-0.1")]
    [InlineData("100.01")]
    [InlineData("\"NaN\"")]
    [InlineData("\"50\"")]
    public async Task BadProgress_IsRejected(string progress)
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");
        var id = await AddFetchedAsync(api, await alice.UserIdAsync(), "<p>Text.</p>");

        var response = await alice.PatchAsync(
            $"/api/articles/{id}", JsonDocument.Parse($$"""{"progressPercent":{{progress}}}""").RootElement);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task AnotherUsersArticle_CannotBeReadOrMarkedAsRead()
    {
        await using var api = await LecternApiFactory.StartAsync(database, new() { ["Auth:RegistrationEnabled"] = "true" });
        using var alice = await api.CreateSignedInClientAsync("alice");
        using var bob = await api.CreateSignedInClientAsync("bob");
        var id = await AddFetchedAsync(api, await alice.UserIdAsync(), "<p>Alice's article.</p>");

        var content = await bob.GetAsync($"/api/articles/{id}/content");
        var progress = await bob.PatchAsync($"/api/articles/{id}", new UpdateArticleRequest(IsArchived: null, IsFavorite: null, ProgressPercent: 90));

        Assert.Equal(HttpStatusCode.NotFound, content.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, progress.StatusCode);
        Assert.Equal(0, (await ApiClient.ReadAsync<ArticleSummary>(await alice.GetAsync($"/api/articles/{id}"))).ProgressPercent);
    }

    private static async Task<long> AddFetchedAsync(LecternApiFactory api, Guid userId, string html)
    {
        await using var db = MariaDbFixture.CreateContext(api.ConnectionString, userId);
        var article = TestData.NewArticle(userId, $"https://example.com/{Guid.NewGuid():N}");
        article.Status = ArticleStatus.Ready;
        article.Title = "A post";
        article.Byline = "Ada";
        article.PublishedAt = Published;
        article.WordCount = 3;
        article.Language = "en";
        article.CanonicalUrl = "https://example.com/canonical";
        article.Content = new ArticleContent { UserId = userId, Html = html, SearchText = "A post" };
        db.Articles.Add(article);
        await db.SaveChangesAsync(Ct);
        return article.Id;
    }

    private static async Task<HttpResponseMessage> GetIfNoneMatchAsync(ApiClient client, long id, EntityTagHeaderValue etag) =>
        await client.SendAsync(new HttpRequestMessage(HttpMethod.Get, $"/api/articles/{id}/content") { Headers = { IfNoneMatch = { etag } } });
}
