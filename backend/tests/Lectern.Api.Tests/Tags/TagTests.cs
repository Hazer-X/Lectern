using System.Net;
using Lectern.Api.Data;
using Lectern.Api.Features.Tags;
using Lectern.Api.Tests.Api;
using Lectern.Api.Tests.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using static Lectern.Api.Features.Articles.ArticleEndpoints;
using static Lectern.Api.Features.Tags.TagEndpoints;

namespace Lectern.Api.Tests.Tags;

public sealed class TagTests(MariaDbFixture database)
{
    [Fact]
    public async Task CreatingATagTwice_ReturnsTheSameTag_WhateverTheCase()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");

        var first = await alice.PostAsync("/api/tags", new TagRequest("  Rust  "));
        var again = await alice.PostAsync("/api/tags", new TagRequest("rust"));

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        var created = await ApiClient.ReadAsync<TagSummary>(first);
        Assert.Equal("Rust", created.Name);
        Assert.Equal(created.Id, (await ApiClient.ReadAsync<TagSummary>(again)).Id);
        Assert.Single(await TagsAsync(alice));
    }

    [Fact]
    public async Task LosingARaceToCreateTheSameTag_ReturnsTheTagThatWon()
    {
        LecternApiFactory? factory = null;
        var competitor = new CreateTheSameTagFirst(() => factory!.ConnectionString);
        await using var api = factory = await LecternApiFactory.StartAsync(
            database, configureServices: services => services.ConfigureDbContext<LecternDbContext>(o => o.AddInterceptors(competitor)));
        using var alice = await api.CreateSignedInClientAsync("alice");

        var response = await alice.PostAsync("/api/tags", new TagRequest("rust"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(competitor.InsertedId, (await ApiClient.ReadAsync<TagSummary>(response)).Id);
        Assert.Equal("RUST", Assert.Single(await TagsAsync(alice)).Name);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("bell\u0007")]
    [InlineData(null)]
    public async Task BadNames_AreRejected(string? name)
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");

        Assert.Equal(HttpStatusCode.BadRequest, (await alice.PostAsync("/api/tags", new TagRequest(name))).StatusCode);
    }

    [Fact]
    public async Task OverlongName_IsRejected()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");

        var response = await alice.PostAsync("/api/tags", new TagRequest(new string('t', 65)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task TaggingAnArticle_ShowsTheTagsInSummariesAndFiltersTheList()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");
        var rust = await CreateTagAsync(alice, "rust");
        var async = await CreateTagAsync(alice, "async");
        var tagged = await SaveAsync(alice, "https://example.com/tagged");
        await SaveAsync(alice, "https://example.com/untagged");

        var summary = await ApiClient.ReadAsync<ArticleSummary>(
            await alice.PutAsync($"/api/articles/{tagged.Id}/tags", new SetArticleTagsRequest([rust.Id, async.Id, rust.Id])));

        Assert.Equal(["async", "rust"], summary.Tags.Select(t => t.Name));
        var filtered = await ApiClient.ReadAsync<ArticlePage>(await alice.GetAsync($"/api/articles?tag={rust.Id}"));
        Assert.Equal(tagged.Id, Assert.Single(filtered.Items).Id);
        Assert.Equal(["async", "rust"], Assert.Single(filtered.Items).Tags.Select(t => t.Name));
        var resaved = await ApiClient.ReadAsync<ArticleSummary>(
            await alice.PostAsync("/api/articles", new SaveArticleRequest("https://example.com/tagged")));
        Assert.Equal(2, resaved.Tags.Count);
        Assert.Equal([("async", 1), ("rust", 1)], (await TagsAsync(alice)).Select(t => (t.Name, t.ArticleCount)));
    }

    [Fact]
    public async Task SettingTags_ReplacesTheWholeSet()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");
        var rust = await CreateTagAsync(alice, "rust");
        var go = await CreateTagAsync(alice, "go");
        var article = await SaveAsync(alice, "https://example.com/post");
        await alice.PutAsync($"/api/articles/{article.Id}/tags", new SetArticleTagsRequest([rust.Id]));

        var swapped = await ApiClient.ReadAsync<ArticleSummary>(
            await alice.PutAsync($"/api/articles/{article.Id}/tags", new SetArticleTagsRequest([go.Id])));
        var cleared = await ApiClient.ReadAsync<ArticleSummary>(
            await alice.PutAsync($"/api/articles/{article.Id}/tags", new SetArticleTagsRequest([])));

        Assert.Equal(["go"], swapped.Tags.Select(t => t.Name));
        Assert.Empty(cleared.Tags);
    }

    [Fact]
    public async Task BadTagLists_AreRejected()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");
        var article = await SaveAsync(alice, "https://example.com/post");
        var path = $"/api/articles/{article.Id}/tags";

        Assert.Equal(HttpStatusCode.BadRequest, (await alice.PutAsync(path, new SetArticleTagsRequest(null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await alice.PutAsync(path, new SetArticleTagsRequest([999_999]))).StatusCode);
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await alice.PutAsync(path, new SetArticleTagsRequest(Enumerable.Range(1, MaxTagsPerArticle + 1).Select(i => (long)i).ToList()))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await alice.PutAsync("/api/articles/999999/tags", new SetArticleTagsRequest([]))).StatusCode);
    }

    [Fact]
    public async Task Rename_ChangesTheName_ButNotIntoAnotherTagsName()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");
        var rust = await CreateTagAsync(alice, "rust");
        await CreateTagAsync(alice, "go");

        var recased = await alice.PatchAsync($"/api/tags/{rust.Id}", new TagRequest("Rust"));
        var clash = await alice.PatchAsync($"/api/tags/{rust.Id}", new TagRequest("GO"));
        var missing = await alice.PatchAsync("/api/tags/999999", new TagRequest("anything"));

        Assert.Equal("Rust", (await ApiClient.ReadAsync<TagSummary>(recased)).Name);
        Assert.Equal(HttpStatusCode.Conflict, clash.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(["go", "Rust"], (await TagsAsync(alice)).Select(t => t.Name));
    }

    [Fact]
    public async Task DeletingATag_RemovesItFromArticles_ButKeepsTheArticles()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");
        var rust = await CreateTagAsync(alice, "rust");
        var article = await SaveAsync(alice, "https://example.com/post");
        await alice.PutAsync($"/api/articles/{article.Id}/tags", new SetArticleTagsRequest([rust.Id]));

        var response = await alice.DeleteAsync($"/api/tags/{rust.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(await TagsAsync(alice));
        Assert.Empty((await ApiClient.ReadAsync<ArticleSummary>(await alice.GetAsync($"/api/articles/{article.Id}"))).Tags);
    }

    [Fact]
    public async Task AnotherUsersTags_AreInvisibleAndUntouchable()
    {
        await using var api = await LecternApiFactory.StartAsync(database, new() { ["Auth:RegistrationEnabled"] = "true" });
        using var alice = await api.CreateSignedInClientAsync("alice");
        using var bob = await api.CreateSignedInClientAsync("bob");
        var alicesTag = await CreateTagAsync(alice, "private");
        var alicesArticle = await SaveAsync(alice, "https://example.com/alice");
        var bobsArticle = await SaveAsync(bob, "https://example.com/bob");

        Assert.Empty(await TagsAsync(bob));
        Assert.Equal(HttpStatusCode.NotFound, (await bob.PatchAsync($"/api/tags/{alicesTag.Id}", new TagRequest("mine"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.DeleteAsync($"/api/tags/{alicesTag.Id}")).StatusCode);
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await bob.PutAsync($"/api/articles/{bobsArticle.Id}/tags", new SetArticleTagsRequest([alicesTag.Id]))).StatusCode);
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await bob.PutAsync($"/api/articles/{alicesArticle.Id}/tags", new SetArticleTagsRequest([]))).StatusCode);
        Assert.Empty((await ApiClient.ReadAsync<ArticlePage>(await bob.GetAsync($"/api/articles?tag={alicesTag.Id}"))).Items);

        // Bob may use the same name: tag names are unique per user.
        Assert.Equal(HttpStatusCode.Created, (await bob.PostAsync("/api/tags", new TagRequest("private"))).StatusCode);
        Assert.Equal("private", Assert.Single(await TagsAsync(alice)).Name);
    }

    private static async Task<TagSummary> CreateTagAsync(ApiClient client, string name) =>
        await ApiClient.ReadAsync<TagSummary>(await client.PostAsync("/api/tags", new TagRequest(name)));

    private static async Task<List<TagSummary>> TagsAsync(ApiClient client) =>
        await ApiClient.ReadAsync<List<TagSummary>>(await client.GetAsync("/api/tags"));

    private static async Task<ArticleSummary> SaveAsync(ApiClient client, string url) =>
        await ApiClient.ReadAsync<ArticleSummary>(await client.PostAsync("/api/articles", new SaveArticleRequest(url)));

    /// <summary>Just before the endpoint inserts a tag, inserts the same name (in capitals) from another connection.</summary>
    private sealed class CreateTheSameTagFirst(Func<string> connectionString) : SaveChangesInterceptor
    {
        public long? InsertedId { get; private set; }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            var pending = eventData.Context?.ChangeTracker.Entries<Tag>().FirstOrDefault(e => e.State == EntityState.Added)?.Entity;
            if (InsertedId is null && pending is not null)
            {
                await using var other = MariaDbFixture.CreateContext(connectionString(), pending.UserId);
                var tag = new Tag { UserId = pending.UserId, Name = pending.Name.ToUpperInvariant() };
                other.Tags.Add(tag);
                await other.SaveChangesAsync(cancellationToken);
                InsertedId = tag.Id;
            }

            return result;
        }
    }
}
