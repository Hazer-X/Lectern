using System.Net;
using Lectern.Api.Features.Articles;
using Lectern.Api.Features.Auth;
using Lectern.Api.Tests.Api;
using Lectern.Api.Tests.Data;
using Microsoft.EntityFrameworkCore;
using static Lectern.Api.Features.Articles.ArticleEndpoints;

namespace Lectern.Api.Tests.Articles;

public sealed class ArticleListTests(MariaDbFixture database)
{
    private static readonly DateTimeOffset Day = new(2026, 11, 1, 9, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Views_ShowInboxArchiveAndFavorites()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");
        var user = await UserIdAsync(alice);
        var unread = await AddAsync(api, user, "unread", Day);
        var archived = await AddAsync(api, user, "archived", Day.AddHours(1), archived: true);
        var starred = await AddAsync(api, user, "starred", Day.AddHours(2), favorite: true);
        var starredAndArchived = await AddAsync(api, user, "both", Day.AddHours(3), archived: true, favorite: true);

        Assert.Equal([starred, unread], await IdsAsync(alice, "/api/articles"));
        Assert.Equal([starred, unread], await IdsAsync(alice, "/api/articles?view=inbox"));
        Assert.Equal([starredAndArchived, archived], await IdsAsync(alice, "/api/articles?view=archive"));
        Assert.Equal([starredAndArchived, starred], await IdsAsync(alice, "/api/articles?view=favorites"));
    }

    [Fact]
    public async Task Pages_ListEveryArticleOnceNewestFirst_EvenWhenArticlesAreSavedMeanwhile()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");
        var user = await UserIdAsync(alice);
        var expected = new List<long>();
        for (var i = 0; i < 5; i++)
        {
            expected.Insert(0, await AddAsync(api, user, $"post-{i}", Day.AddMinutes(i)));
        }

        // Same SavedAt as post-2 (index 2, newest first) but a higher Id, so it sorts just before it.
        expected.Insert(2, await AddAsync(api, user, "same-time", Day.AddMinutes(2)));

        var first = await PageAsync(alice, "/api/articles?limit=2");
        await AddAsync(api, user, "saved-while-scrolling", Day.AddDays(1));
        var seen = first.Items.Select(a => a.Id).ToList();
        var cursor = first.NextCursor;
        while (cursor is not null)
        {
            var page = await PageAsync(alice, $"/api/articles?limit=2&cursor={cursor}");
            seen.AddRange(page.Items.Select(a => a.Id));
            cursor = page.NextCursor;
        }

        Assert.Equal(expected, seen);
    }

    [Theory]
    [InlineData("ownership", "rust-post")]
    [InlineData("borrow checker", "rust-post")]
    [InlineData("OWNERSHIP", "rust-post")]
    [InlineData("learn", "ai-post")]
    [InlineData("AI", "ai-post")]
    [InlineData("\"AI\" (models) @home", "ai-post")]
    public async Task Search_FindsWordsFromTheBodyText(string query, string expectedTitle)
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");
        var user = await UserIdAsync(alice);
        await AddAsync(api, user, "rust-post", Day, body: "Ownership and the borrow checker explained.");
        await AddAsync(api, user, "ai-post", Day.AddHours(1), body: "How AI models are learning at home.");
        await AddAsync(api, user, "unfetched", Day.AddHours(2));

        var page = await PageAsync(alice, $"/api/articles?q={Uri.EscapeDataString(query)}");

        Assert.Equal(expectedTitle, Assert.Single(page.Items).Title);
    }

    [Fact]
    public async Task Search_RequiresEveryWord()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");
        await AddAsync(api, await UserIdAsync(alice), "rust-post", Day, body: "Ownership and the borrow checker.");

        Assert.Empty((await PageAsync(alice, "/api/articles?q=ownership+python")).Items);
    }

    [Fact]
    public async Task Search_OnlyFindsTheUsersOwnArticles()
    {
        await using var api = await LecternApiFactory.StartAsync(database, new() { ["Auth:RegistrationEnabled"] = "true" });
        using var alice = await api.CreateSignedInClientAsync("alice");
        using var bob = await api.CreateSignedInClientAsync("bob");
        await AddAsync(api, await UserIdAsync(alice), "secret", Day, body: "Alice's private notes on zeppelins.");

        Assert.Empty((await PageAsync(bob, "/api/articles?q=zeppelins")).Items);
        Assert.Single((await PageAsync(alice, "/api/articles?q=zeppelins")).Items);
    }

    [Theory]
    [InlineData("limit=0")]
    [InlineData("limit=101")]
    [InlineData("cursor=not-a-cursor")]
    [InlineData("view=everything")]
    [InlineData("view=7")]
    [InlineData("limit=abc")]
    public async Task BadListParameters_Return400(string query)
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");

        Assert.Equal(HttpStatusCode.BadRequest, (await alice.GetAsync($"/api/articles?{query}")).StatusCode);
    }

    [Fact]
    public async Task OverlongSearch_Returns400()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");

        var response = await alice.GetAsync($"/api/articles?q={new string('a', FullTextQuery.MaxLength + 1)}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Update_ChangesOnlyTheGivenFields()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");
        var id = await AddAsync(api, await UserIdAsync(alice), "post", Day, favorite: true);

        var archived = await ApiClient.ReadAsync<ArticleSummary>(
            await alice.PatchAsync($"/api/articles/{id}", new UpdateArticleRequest(IsArchived: true, IsFavorite: null)));
        var unstarred = await ApiClient.ReadAsync<ArticleSummary>(
            await alice.PatchAsync($"/api/articles/{id}", new UpdateArticleRequest(IsArchived: null, IsFavorite: false)));

        Assert.True(archived.IsArchived);
        Assert.True(archived.IsFavorite);
        Assert.True(unstarred.IsArchived);
        Assert.False(unstarred.IsFavorite);
    }

    [Fact]
    public async Task Delete_RemovesTheArticleAndItsContent()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");
        var user = await UserIdAsync(alice);
        var id = await AddAsync(api, user, "post", Day, body: "Some text.");

        var response = await alice.DeleteAsync($"/api/articles/{id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await alice.GetAsync($"/api/articles/{id}")).StatusCode);
        await using var db = MariaDbFixture.CreateContext(api.ConnectionString, user);
        Assert.False(await db.ArticleContents.AnyAsync(Ct));
    }

    [Fact]
    public async Task AnotherUsersArticle_CannotBeChangedOrDeleted()
    {
        await using var api = await LecternApiFactory.StartAsync(database, new() { ["Auth:RegistrationEnabled"] = "true" });
        using var alice = await api.CreateSignedInClientAsync("alice");
        using var bob = await api.CreateSignedInClientAsync("bob");
        var id = await AddAsync(api, await UserIdAsync(alice), "post", Day);

        var update = await bob.PatchAsync($"/api/articles/{id}", new UpdateArticleRequest(IsArchived: true, IsFavorite: true));
        var delete = await bob.DeleteAsync($"/api/articles/{id}");

        Assert.Equal(HttpStatusCode.NotFound, update.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);
        var article = await ApiClient.ReadAsync<ArticleSummary>(await alice.GetAsync($"/api/articles/{id}"));
        Assert.False(article.IsArchived);
        Assert.False(article.IsFavorite);
        Assert.Empty((await PageAsync(bob, "/api/articles")).Items);
    }

    /// <summary>
    /// Adds an article straight to the database with a fixed SavedAt; with <paramref name="body"/> it is fetched,
    /// and its search text is the title plus the body, like the fetch queue stores it.
    /// </summary>
    private static async Task<long> AddAsync(
        LecternApiFactory api, Guid userId, string title, DateTimeOffset savedAt,
        bool archived = false, bool favorite = false, string? body = null)
    {
        await using var db = MariaDbFixture.CreateContext(api.ConnectionString, userId);
        var article = TestData.NewArticle(userId, $"https://example.com/{title}");
        article.Title = title;
        article.SavedAt = savedAt;
        article.IsArchived = archived;
        article.IsFavorite = favorite;
        if (body is not null)
        {
            article.Status = ArticleStatus.Ready;
            article.Content = new ArticleContent { UserId = userId, Html = $"<p>{body}</p>", SearchText = $"{title}\n{body}" };
        }

        db.Articles.Add(article);
        await db.SaveChangesAsync(Ct);
        return article.Id;
    }

    private static async Task<ArticlePage> PageAsync(ApiClient client, string path) =>
        await ApiClient.ReadAsync<ArticlePage>(await client.GetAsync(path));

    private static async Task<List<long>> IdsAsync(ApiClient client, string path) =>
        (await PageAsync(client, path)).Items.Select(a => a.Id).ToList();

    private static async Task<Guid> UserIdAsync(ApiClient client) =>
        (await ApiClient.ReadAsync<AuthEndpoints.UserResponse>(await client.GetAsync("/api/auth/me"))).Id;
}
