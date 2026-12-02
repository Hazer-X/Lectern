using System.Net;
using System.Text;
using Lectern.Api.Features.Articles;
using Lectern.Api.Features.Highlights;
using Lectern.Api.Features.Imports;
using Lectern.Api.Features.Settings;
using Lectern.Api.Features.Tags;
using Lectern.Api.Features.Tokens;
using Lectern.Api.Tests.Api;
using Lectern.Api.Tests.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Lectern.Api.Tests;

/// <summary>
/// Enumerates every registered /api/* endpoint from the live EndpointDataSource and verifies that user B cannot read,
/// modify or delete user A's resources. Adding a new API endpoint fails this test until it is covered here.
/// </summary>
public sealed class IsolationSweepTests(MariaDbFixture database)
{
    private const string AliceSecretMarker = "alice-private-marker-9f4e2a";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Public or session-lifecycle endpoints that do not target another user's resources.</summary>
    private static readonly HashSet<EndpointKey> AuthLifecycleEndpoints =
    [
        new("GET", "/api/auth/antiforgery"),
        new("GET", "/api/auth/options"),
        new("POST", "/api/auth/register"),
        new("POST", "/api/auth/login"),
        new("POST", "/api/auth/logout"),
        new("GET", "/api/auth/me"),
        new("GET", "/api/auth/oidc/login"),
        new("GET", "/api/auth/oidc/complete"),
    ];

    [Fact]
    public async Task EveryApiEndpoint_IsAccountedFor_AndEnforcesPerUserIsolation()
    {
        await using var api = await LecternApiFactory.StartAsync(
            database,
            new() { ["Auth:RegistrationEnabled"] = "true" });

        using var alice = await api.CreateSignedInClientAsync("alice");
        using var bob = await api.CreateSignedInClientAsync("bob");

        var aliceData = await SeedAliceResourcesAsync(api, alice);
        var bobArticle = await ApiClient.ReadAsync<ArticleEndpoints.ArticleSummary>(
            await bob.PostAsync("/api/articles", new ArticleEndpoints.SaveArticleRequest("https://example.com/bob-own")));

        var probes = new Dictionary<EndpointKey, Func<Task>>
        {
            [new("GET", "/api/articles")] = async () =>
            {
                var body = await ReadOkBodyAsync(await bob.GetAsync($"/api/articles?q={AliceSecretMarker}"));
                Assert.DoesNotContain(AliceSecretMarker, body, StringComparison.Ordinal);
                Assert.DoesNotContain(aliceData.ArticleUrl, body, StringComparison.Ordinal);
            },
            [new("POST", "/api/articles")] = async () =>
            {
                // Saving Alice's exact URL creates Bob's own copy, never modifying or returning Alice's article id.
                var response = await bob.PostAsync("/api/articles", new ArticleEndpoints.SaveArticleRequest(aliceData.ArticleUrl));
                var created = await ApiClient.ReadAsync<ArticleEndpoints.ArticleSummary>(response);
                Assert.NotEqual(aliceData.ArticleId, created.Id);
            },
            [new("GET", "/api/articles/{id:long}")] = async () =>
                Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"/api/articles/{aliceData.ArticleId}")).StatusCode),
            [new("GET", "/api/articles/{id:long}/content")] = async () =>
                Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"/api/articles/{aliceData.ArticleId}/content")).StatusCode),
            [new("PATCH", "/api/articles/{id:long}")] = async () =>
                Assert.Equal(
                    HttpStatusCode.NotFound,
                    (await bob.PatchAsync($"/api/articles/{aliceData.ArticleId}", new ArticleEndpoints.UpdateArticleRequest(true, true, 99))).StatusCode),
            [new("DELETE", "/api/articles/{id:long}")] = async () =>
                Assert.Equal(HttpStatusCode.NotFound, (await bob.DeleteAsync($"/api/articles/{aliceData.ArticleId}")).StatusCode),
            [new("PUT", "/api/articles/{id:long}/tags")] = async () =>
            {
                Assert.Equal(
                    HttpStatusCode.NotFound,
                    (await bob.PutAsync($"/api/articles/{aliceData.ArticleId}/tags", new TagEndpoints.SetArticleTagsRequest([]))).StatusCode);
                Assert.Equal(
                    HttpStatusCode.BadRequest,
                    (await bob.PutAsync($"/api/articles/{bobArticle.Id}/tags", new TagEndpoints.SetArticleTagsRequest([aliceData.TagId]))).StatusCode);
            },
            [new("GET", "/api/tags")] = async () =>
            {
                var body = await ReadOkBodyAsync(await bob.GetAsync("/api/tags"));
                Assert.DoesNotContain(aliceData.TagName, body, StringComparison.Ordinal);
            },
            [new("POST", "/api/tags")] = async () =>
            {
                var created = await ApiClient.ReadAsync<TagEndpoints.TagSummary>(
                    await bob.PostAsync("/api/tags", new TagEndpoints.TagRequest(aliceData.TagName)));
                Assert.NotEqual(aliceData.TagId, created.Id);
            },
            [new("PATCH", "/api/tags/{id:long}")] = async () =>
                Assert.Equal(
                    HttpStatusCode.NotFound,
                    (await bob.PatchAsync($"/api/tags/{aliceData.TagId}", new TagEndpoints.TagRequest("hijacked"))).StatusCode),
            [new("DELETE", "/api/tags/{id:long}")] = async () =>
                Assert.Equal(HttpStatusCode.NotFound, (await bob.DeleteAsync($"/api/tags/{aliceData.TagId}")).StatusCode),
            [new("GET", "/api/articles/{id:long}/highlights")] = async () =>
                Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"/api/articles/{aliceData.ArticleId}/highlights")).StatusCode),
            [new("POST", "/api/articles/{id:long}/highlights")] = async () =>
                Assert.Equal(
                    HttpStatusCode.NotFound,
                    (await bob.PostAsync(
                        $"/api/articles/{aliceData.ArticleId}/highlights",
                        new HighlightEndpoints.CreateHighlightRequest("secret", null, null, 0, 6, HighlightColor.Yellow, "intrusion"))).StatusCode),
            [new("PATCH", "/api/highlights/{id:long}")] = async () =>
                Assert.Equal(
                    HttpStatusCode.NotFound,
                    (await bob.PatchAsync($"/api/highlights/{aliceData.HighlightId}", new HighlightEndpoints.UpdateHighlightRequest(HighlightColor.Pink, "edited"))).StatusCode),
            [new("DELETE", "/api/highlights/{id:long}")] = async () =>
                Assert.Equal(HttpStatusCode.NotFound, (await bob.DeleteAsync($"/api/highlights/{aliceData.HighlightId}")).StatusCode),
            [new("GET", "/api/tokens")] = async () =>
            {
                var body = await ReadOkBodyAsync(await bob.GetAsync("/api/tokens"));
                Assert.DoesNotContain(aliceData.TokenName, body, StringComparison.Ordinal);
            },
            [new("POST", "/api/tokens")] = async () =>
            {
                var created = await ApiClient.ReadAsync<TokenEndpoints.CreatedTokenResponse>(
                    await bob.PostAsync("/api/tokens", new TokenEndpoints.CreateTokenRequest("bob-token")));
                Assert.NotEqual(aliceData.TokenId, created.Id);
            },
            [new("DELETE", "/api/tokens/{id:long}")] = async () =>
                Assert.Equal(HttpStatusCode.NotFound, (await bob.DeleteAsync($"/api/tokens/{aliceData.TokenId}")).StatusCode),
            [new("GET", "/api/imports")] = async () =>
            {
                var body = await ReadOkBodyAsync(await bob.GetAsync("/api/imports"));
                Assert.DoesNotContain($"\"id\":{aliceData.ImportJobId}", body, StringComparison.Ordinal);
            },
            [new("POST", "/api/imports")] = async () =>
            {
                using var form = CreateUrlListImportForm("https://example.com/bob-import");
                var response = await bob.PostMultipartAsync("/api/imports", form);
                Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
                var job = await ApiClient.ReadAsync<ImportEndpoints.ImportJobResponse>(response);
                Assert.NotEqual(aliceData.ImportJobId, job.Id);
            },
            [new("GET", "/api/imports/{id:long}")] = async () =>
                Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"/api/imports/{aliceData.ImportJobId}")).StatusCode),
            [new("GET", "/api/export")] = async () =>
            {
                foreach (var format in new[] { "json", "csv" })
                {
                    var body = await ReadOkBodyAsync(await bob.GetAsync($"/api/export?format={format}"));
                    Assert.DoesNotContain(AliceSecretMarker, body, StringComparison.Ordinal);
                    Assert.DoesNotContain(aliceData.HighlightNote, body, StringComparison.Ordinal);
                }
            },
            [new("GET", "/api/settings")] = async () =>
            {
                var settings = await ApiClient.ReadAsync<ReaderSettings>(await bob.GetAsync("/api/settings"));
                Assert.Equal(ReaderTheme.System, settings.Theme);
                Assert.Equal(ReaderFont.Serif, settings.FontFamily);
            },
            [new("PUT", "/api/settings")] = async () =>
            {
                var updated = await ApiClient.ReadAsync<ReaderSettings>(
                    await bob.PutAsync("/api/settings", new SettingsEndpoints.SaveSettingsRequest(ReaderTheme.Dark, ReaderFont.Sans, 16, 72)));
                Assert.Equal(ReaderTheme.Dark, updated.Theme);
            },
        };

        var discovered = DiscoverApiEndpoints(api.Services);
        var uncovered = discovered
            .Where(endpoint => !AuthLifecycleEndpoints.Contains(endpoint) && !probes.ContainsKey(endpoint))
            .OrderBy(endpoint => endpoint.Route, StringComparer.Ordinal)
            .ThenBy(endpoint => endpoint.Method, StringComparer.Ordinal)
            .ToList();
        Assert.True(
            uncovered.Count == 0,
            "New API endpoint(s) are missing from IsolationSweepTests: "
            + string.Join(", ", uncovered.Select(e => $"{e.Method} {e.Route}")));

        var stale = probes.Keys
            .Concat(AuthLifecycleEndpoints)
            .Where(endpoint => !discovered.Contains(endpoint))
            .ToList();
        Assert.True(
            stale.Count == 0,
            "Stale endpoint(s) listed in IsolationSweepTests: "
            + string.Join(", ", stale.Select(e => $"{e.Method} {e.Route}")));

        foreach (var probe in probes.Values)
        {
            await probe();
        }

        // Confirm Alice's data survived every probe untouched.
        var aliceArticle = await ApiClient.ReadAsync<ArticleEndpoints.ArticleSummary>(await alice.GetAsync($"/api/articles/{aliceData.ArticleId}"));
        Assert.False(aliceArticle.IsArchived);
        Assert.False(aliceArticle.IsFavorite);
        Assert.Equal(0, aliceArticle.ProgressPercent);
        Assert.Contains(aliceArticle.Tags, t => t.Id == aliceData.TagId && t.Name == aliceData.TagName);

        var aliceHighlights = await ApiClient.ReadAsync<List<HighlightEndpoints.HighlightResponse>>(
            await alice.GetAsync($"/api/articles/{aliceData.ArticleId}/highlights"));
        var aliceHighlight = Assert.Single(aliceHighlights);
        Assert.Equal(aliceData.HighlightNote, aliceHighlight.Note);

        var aliceTokens = await ApiClient.ReadAsync<List<TokenEndpoints.TokenResponse>>(await alice.GetAsync("/api/tokens"));
        Assert.Contains(aliceTokens, t => t.Id == aliceData.TokenId);

        var aliceSettings = await ApiClient.ReadAsync<ReaderSettings>(await alice.GetAsync("/api/settings"));
        Assert.Equal(ReaderTheme.Sepia, aliceSettings.Theme);
        Assert.Equal(ReaderFont.Mono, aliceSettings.FontFamily);
        Assert.Equal(24, aliceSettings.FontSize);
        Assert.Equal(60, aliceSettings.LineWidth);
    }

    private static async Task<AliceResources> SeedAliceResourcesAsync(LecternApiFactory api, ApiClient alice)
    {
        var aliceId = await alice.UserIdAsync();
        const string articleUrl = "https://example.com/alice-secret-post";
        const string highlightNote = "Alice private note";
        long articleId;
        await using (var db = MariaDbFixture.CreateContext(api.ConnectionString, aliceId))
        {
            var article = TestData.NewFetchedArticle(aliceId, $"<p>{AliceSecretMarker}</p>", articleUrl);
            article.Title = $"Secret {AliceSecretMarker}";
            article.Content!.SearchText = $"{article.Title} {AliceSecretMarker}";
            db.Articles.Add(article);
            await db.SaveChangesAsync(Ct);
            articleId = article.Id;
        }

        var tag = await ApiClient.ReadAsync<TagEndpoints.TagSummary>(
            await alice.PostAsync("/api/tags", new TagEndpoints.TagRequest("alice-only-tag")));
        await ApiClient.ReadAsync<ArticleEndpoints.ArticleSummary>(
            await alice.PutAsync($"/api/articles/{articleId}/tags", new TagEndpoints.SetArticleTagsRequest([tag.Id])));

        var highlight = await ApiClient.ReadAsync<HighlightEndpoints.HighlightResponse>(
            await alice.PostAsync(
                $"/api/articles/{articleId}/highlights",
                new HighlightEndpoints.CreateHighlightRequest(
                    AliceSecretMarker, null, null, 0, AliceSecretMarker.Length, HighlightColor.Yellow, highlightNote)));

        var token = await ApiClient.ReadAsync<TokenEndpoints.CreatedTokenResponse>(
            await alice.PostAsync("/api/tokens", new TokenEndpoints.CreateTokenRequest("alice-secret-token")));

        using var importForm = CreateUrlListImportForm("https://example.com/alice-imported");
        var importJob = await ApiClient.ReadAsync<ImportEndpoints.ImportJobResponse>(
            await alice.PostMultipartAsync("/api/imports", importForm));

        await ApiClient.ReadAsync<ReaderSettings>(
            await alice.PutAsync("/api/settings", new SettingsEndpoints.SaveSettingsRequest(ReaderTheme.Sepia, ReaderFont.Mono, 24, 60)));

        return new AliceResources(articleId, articleUrl, tag.Id, tag.Name, highlight.Id, highlightNote, token.Id, token.Name, importJob.Id);
    }

    private static HashSet<EndpointKey> DiscoverApiEndpoints(IServiceProvider services)
    {
        var endpoints = new HashSet<EndpointKey>();
        foreach (var endpoint in services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>())
        {
            var raw = endpoint.RoutePattern.RawText;
            if (string.IsNullOrEmpty(raw))
            {
                continue;
            }

            var normalized = "/" + raw.Trim('/');
            if (!normalized.StartsWith("/api/", StringComparison.Ordinal))
            {
                continue;
            }

            var methods = endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [];
            foreach (var method in methods)
            {
                endpoints.Add(new EndpointKey(method.ToUpperInvariant(), normalized));
            }
        }

        return endpoints;
    }

    private static MultipartFormDataContent CreateUrlListImportForm(string url) =>
        new()
        {
            { new StringContent("UrlList"), "source" },
            { new ByteArrayContent(Encoding.UTF8.GetBytes(url + "\n")), "file", "urls.txt" },
        };

    private static async Task<string> ReadOkBodyAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync(Ct);
    }

    private readonly record struct EndpointKey(string Method, string Route);

    private sealed record AliceResources(
        long ArticleId,
        string ArticleUrl,
        long TagId,
        string TagName,
        long HighlightId,
        string HighlightNote,
        long TokenId,
        string TokenName,
        long ImportJobId);
}
