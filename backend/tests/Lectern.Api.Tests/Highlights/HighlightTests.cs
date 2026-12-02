using System.Net;
using Lectern.Api.Features.Highlights;
using Lectern.Api.Tests.Api;
using Lectern.Api.Tests.Data;
using Microsoft.EntityFrameworkCore;
using static Lectern.Api.Features.Articles.ArticleEndpoints;
using static Lectern.Api.Features.Highlights.HighlightEndpoints;

namespace Lectern.Api.Tests.Highlights;

public sealed class HighlightTests(MariaDbFixture database)
{
    private const string Text = "The quick brown fox jumps over the lazy dog.";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task CreatedHighlights_AreListedInTextOrder()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");
        var id = await AddFetchedAsync(api, await alice.UserIdAsync());

        var response = await alice.PostAsync($"/api/articles/{id}/highlights", Quote("lazy dog", note: "  A note.  "));
        var earlier = await ApiClient.ReadAsync<HighlightResponse>(
            await alice.PostAsync($"/api/articles/{id}/highlights", Quote("quick", HighlightColor.Green)));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await ApiClient.ReadAsync<HighlightResponse>(response);
        Assert.Equal($"/api/highlights/{created.Id}", response.Headers.Location?.OriginalString);
        Assert.Equal(
            new HighlightResponse(created.Id, id, "lazy dog", "over the ", ".", 35, 43, HighlightColor.Yellow, "A note.", created.CreatedAt),
            created);
        Assert.Equal(HighlightColor.Green, earlier.Color);
        Assert.Equal([earlier.Id, created.Id], (await HighlightsAsync(alice, id)).Select(h => h.Id));
    }

    [Fact]
    public async Task Update_ChangesOnlyWhatIsSent_AndAnEmptyNoteRemovesIt()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");
        var id = await AddFetchedAsync(api, await alice.UserIdAsync());
        var highlight = await CreateAsync(alice, id, Quote("fox", note: "First note."));
        var path = $"/api/highlights/{highlight.Id}";

        var recolored = await ApiClient.ReadAsync<HighlightResponse>(await alice.PatchAsync(path, new UpdateHighlightRequest(HighlightColor.Pink, Note: null)));
        var renoted = await ApiClient.ReadAsync<HighlightResponse>(await alice.PatchAsync(path, new UpdateHighlightRequest(Color: null, Note: "Second note.")));
        var cleared = await ApiClient.ReadAsync<HighlightResponse>(await alice.PatchAsync(path, new UpdateHighlightRequest(Color: null, Note: " ")));

        Assert.Equal((HighlightColor.Pink, "First note."), (recolored.Color, recolored.Note));
        Assert.Equal((HighlightColor.Pink, "Second note."), (renoted.Color, renoted.Note));
        Assert.Null(cleared.Note);
        Assert.Equal(cleared, Assert.Single(await HighlightsAsync(alice, id)));
    }

    [Fact]
    public async Task Delete_RemovesTheHighlight()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");
        var id = await AddFetchedAsync(api, await alice.UserIdAsync());
        var highlight = await CreateAsync(alice, id, Quote("fox"));

        var deleted = await alice.DeleteAsync($"/api/highlights/{highlight.Id}");
        var again = await alice.DeleteAsync($"/api/highlights/{highlight.Id}");

        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, again.StatusCode);
        Assert.Empty(await HighlightsAsync(alice, id));
    }

    [Fact]
    public async Task DeletingTheArticle_DeletesItsHighlights()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");
        var user = await alice.UserIdAsync();
        var id = await AddFetchedAsync(api, user);
        await CreateAsync(alice, id, Quote("fox"));

        await alice.DeleteAsync($"/api/articles/{id}");

        await using var db = MariaDbFixture.CreateContext(api.ConnectionString, user);
        Assert.False(await db.Highlights.AnyAsync(Ct));
    }

    [Fact]
    public async Task TheLongestQuoteAndNote_AreAccepted()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");
        var id = await AddFetchedAsync(api, await alice.UserIdAsync());
        var quote = new string('q', Highlight.MaxQuoteLength);
        var note = new string('n', Highlight.MaxNoteLength);

        var created = await CreateAsync(alice, id, new CreateHighlightRequest(quote, null, null, 0, quote.Length, null, note));

        Assert.Equal((quote, note), (created.Quote, created.Note));
    }

    public static TheoryData<string> BadCreateRequests() => new()
    {
        """{"quote":"","startOffset":0,"endOffset":0}""",
        """{"quote":"   ","startOffset":0,"endOffset":3}""",
        """{"startOffset":0,"endOffset":3}""",
        """{"quote":"fox","startOffset":-1,"endOffset":2}""",
        """{"quote":"fox","endOffset":3}""",
        """{"quote":"fox","startOffset":16,"endOffset":20}""",
        """{"quote":"fox","startOffset":16}""",
        """{"quote":"fox","startOffset":2147483647,"endOffset":-2147483646}""",
        """{"quote":"fox","startOffset":16,"endOffset":19,"color":7}""",
        """{"quote":"fox","startOffset":16,"endOffset":19,"color":"Purple"}""",
        """{"quote":"\ud800","startOffset":0,"endOffset":1}""",
        $$"""{"quote":"{{new string('q', Highlight.MaxQuoteLength + 1)}}","startOffset":0,"endOffset":{{Highlight.MaxQuoteLength + 1}}}""",
        $$"""{"quote":"fox","prefix":"{{new string('p', Highlight.MaxContextLength + 1)}}","startOffset":16,"endOffset":19}""",
        $$"""{"quote":"fox","suffix":"{{new string('s', Highlight.MaxContextLength + 1)}}","startOffset":16,"endOffset":19}""",
        $$"""{"quote":"fox","startOffset":16,"endOffset":19,"note":" {{new string('n', Highlight.MaxNoteLength + 1)}} "}""",
    };

    [Theory]
    [MemberData(nameof(BadCreateRequests))]
    public async Task BadHighlights_AreRejected(string body)
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");
        var id = await AddFetchedAsync(api, await alice.UserIdAsync());

        var response = await alice.SendJsonAsync(HttpMethod.Post, $"/api/articles/{id}/highlights", body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(await HighlightsAsync(alice, id));
    }

    [Theory]
    [InlineData("""{"color":7}""")]
    [InlineData("""{"color":"Purple"}""")]
    [InlineData("""{"note":"\ud800"}""")]
    public async Task BadUpdates_AreRejected(string body)
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");
        var id = await AddFetchedAsync(api, await alice.UserIdAsync());
        var highlight = await CreateAsync(alice, id, Quote("fox"));

        var response = await alice.SendJsonAsync(HttpMethod.Patch, $"/api/highlights/{highlight.Id}", body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(highlight, Assert.Single(await HighlightsAsync(alice, id)));
    }

    [Fact]
    public async Task AnOverlongNote_IsRejectedOnUpdate()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");
        var id = await AddFetchedAsync(api, await alice.UserIdAsync());
        var highlight = await CreateAsync(alice, id, Quote("fox"));

        var response = await alice.PatchAsync(
            $"/api/highlights/{highlight.Id}", new UpdateHighlightRequest(Color: null, new string('n', Highlight.MaxNoteLength + 1)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(Assert.Single(await HighlightsAsync(alice, id)).Note);
    }

    [Fact]
    public async Task AnArticleWithoutText_CannotBeHighlighted()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");
        var pending = await ApiClient.ReadAsync<ArticleSummary>(await alice.PostAsync("/api/articles", new SaveArticleRequest("https://example.com/later")));

        var notFetched = await alice.PostAsync($"/api/articles/{pending.Id}/highlights", Quote("fox"));
        var missing = await alice.PostAsync("/api/articles/999999/highlights", Quote("fox"));

        Assert.Equal(HttpStatusCode.Conflict, notFetched.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Empty(await HighlightsAsync(alice, pending.Id));
        Assert.Equal(HttpStatusCode.NotFound, (await alice.GetAsync("/api/articles/999999/highlights")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await alice.PatchAsync("/api/highlights/999999", new UpdateHighlightRequest(HighlightColor.Blue, null))).StatusCode);
    }

    [Fact]
    public async Task AnArticle_HasAtMostTheMaximumNumberOfHighlights()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");
        var user = await alice.UserIdAsync();
        var id = await AddFetchedAsync(api, user);
        await using (var db = MariaDbFixture.CreateContext(api.ConnectionString, user))
        {
            db.Highlights.AddRange(Enumerable.Range(0, Highlight.MaxPerArticle - 1).Select(_ => new Highlight
            {
                UserId = user,
                ArticleId = id,
                Quote = "fox",
                StartOffset = 16,
                EndOffset = 19,
                CreatedAt = DateTimeOffset.UtcNow,
            }));
            await db.SaveChangesAsync(Ct);
        }

        var last = await alice.PostAsync($"/api/articles/{id}/highlights", Quote("dog"));
        var tooMany = await alice.PostAsync($"/api/articles/{id}/highlights", Quote("dog"));

        Assert.Equal(HttpStatusCode.Created, last.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, tooMany.StatusCode);
    }

    [Fact]
    public async Task AnotherUsersHighlights_AreInvisibleAndUntouchable()
    {
        await using var api = await LecternApiFactory.StartAsync(database, new() { ["Auth:RegistrationEnabled"] = "true" });
        using var alice = await api.CreateSignedInClientAsync("alice");
        using var bob = await api.CreateSignedInClientAsync("bob");
        var id = await AddFetchedAsync(api, await alice.UserIdAsync());
        var highlight = await CreateAsync(alice, id, Quote("fox", note: "Alice's note."));

        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"/api/articles/{id}/highlights")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.PostAsync($"/api/articles/{id}/highlights", Quote("dog"))).StatusCode);
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await bob.PatchAsync($"/api/highlights/{highlight.Id}", new UpdateHighlightRequest(HighlightColor.Pink, "Bob's note."))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.DeleteAsync($"/api/highlights/{highlight.Id}")).StatusCode);
        Assert.Equal(highlight, Assert.Single(await HighlightsAsync(alice, id)));
    }

    /// <summary>A request for the first <paramref name="quote"/> in <see cref="Text"/>, with up to 9 characters around it.</summary>
    private static CreateHighlightRequest Quote(string quote, HighlightColor? color = null, string? note = null)
    {
        var start = Text.IndexOf(quote, StringComparison.Ordinal);
        var end = start + quote.Length;
        return new CreateHighlightRequest(
            quote, Text[Math.Max(0, start - 9)..start], Text[end..Math.Min(Text.Length, end + 9)], start, end, color, note);
    }

    private static async Task<HighlightResponse> CreateAsync(ApiClient client, long articleId, CreateHighlightRequest request) =>
        await ApiClient.ReadAsync<HighlightResponse>(await client.PostAsync($"/api/articles/{articleId}/highlights", request));

    private static async Task<List<HighlightResponse>> HighlightsAsync(ApiClient client, long articleId) =>
        await ApiClient.ReadAsync<List<HighlightResponse>>(await client.GetAsync($"/api/articles/{articleId}/highlights"));

    private static async Task<long> AddFetchedAsync(LecternApiFactory api, Guid userId)
    {
        await using var db = MariaDbFixture.CreateContext(api.ConnectionString, userId);
        var article = TestData.NewFetchedArticle(userId, $"<p>{Text}</p>");
        db.Articles.Add(article);
        await db.SaveChangesAsync(Ct);
        return article.Id;
    }
}
