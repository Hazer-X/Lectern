using System.Net;
using Lectern.Api.Data;
using Lectern.Api.Features.Auth;
using Lectern.Api.Features.Tokens;
using Lectern.Api.Tests.Api;
using Lectern.Api.Tests.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Lectern.Api.Tests.Tokens;

public sealed class TokenTests(MariaDbFixture database)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task CreatedToken_IsShownOnce_AndOnlyItsHashIsStored()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");

        var created = await CreateTokenAsync(alice, "bookmarklet");
        var listed = await alice.GetAsync("/api/tokens");

        Assert.StartsWith(ApiTokenSecret.Prefix, created.Token, StringComparison.Ordinal);
        Assert.DoesNotContain(created.Token, await listed.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        await using var db = MariaDbFixture.CreateContext(api.ConnectionString, userId: null);
        var stored = await db.ApiTokens.IgnoreQueryFilters().SingleAsync(Ct);
        Assert.Equal(ApiTokenSecret.Hash(created.Token), stored.TokenHash);
    }

    [Fact]
    public async Task ValidToken_SavesForItsOwner_WithoutAnAntiforgeryToken()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");
        var me = await ApiClient.ReadAsync<AuthEndpoints.UserResponse>(await alice.GetAsync("/api/auth/me"));
        var created = await CreateTokenAsync(alice, "phone");
        using var script = api.CreateApiClient();

        var saved = await script.PostWithoutAntiforgeryAsync("/api/articles", new { url = "https://example.com/post" }, created.Token);

        Assert.Equal(HttpStatusCode.Accepted, saved.StatusCode);
        await using var db = MariaDbFixture.CreateContext(api.ConnectionString, me.Id);
        Assert.Equal("https://example.com/post", (await db.Articles.SingleAsync(Ct)).Url);
        Assert.NotNull((await db.ApiTokens.SingleAsync(Ct)).LastUsedAt);
    }

    [Fact]
    public async Task LastUsedAt_IsWrittenAtMostOnceAMinute()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");
        var created = await CreateTokenAsync(alice, "phone");
        using var script = api.CreateApiClient();
        await using var db = MariaDbFixture.CreateContext(api.ConnectionString, userId: null);
        var tokens = db.ApiTokens.IgnoreQueryFilters().AsNoTracking();

        await script.PostWithoutAntiforgeryAsync("/api/articles", new { url = "https://example.com/1" }, created.Token);
        var first = (await tokens.SingleAsync(Ct)).LastUsedAt;
        await script.PostWithoutAntiforgeryAsync("/api/articles", new { url = "https://example.com/2" }, created.Token);
        var second = (await tokens.SingleAsync(Ct)).LastUsedAt;

        var longAgo = first!.Value.AddMinutes(-5);
        await db.ApiTokens.IgnoreQueryFilters().ExecuteUpdateAsync(t => t.SetProperty(x => x.LastUsedAt, longAgo), Ct);
        await script.PostWithoutAntiforgeryAsync("/api/articles", new { url = "https://example.com/3" }, created.Token);
        var third = (await tokens.SingleAsync(Ct)).LastUsedAt;

        Assert.Equal(first, second);
        Assert.True(third > longAgo, "A stale LastUsedAt is refreshed.");
    }

    [Fact]
    public async Task RevokedOrUnknownToken_CannotSave()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");
        var created = await CreateTokenAsync(alice, "old");
        using var script = api.CreateApiClient();

        Assert.Equal(HttpStatusCode.NoContent, (await alice.DeleteAsync($"/api/tokens/{created.Id}")).StatusCode);

        var body = new { url = "https://example.com/post" };
        Assert.Equal(HttpStatusCode.Unauthorized, (await script.PostWithoutAntiforgeryAsync("/api/articles", body, created.Token)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await script.PostWithoutAntiforgeryAsync("/api/articles", body, "lec_made-up")).StatusCode);
    }

    [Fact]
    public async Task Token_IsRejectedOnCookieOnlyEndpoints()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");
        var created = await CreateTokenAsync(alice, "phone");
        using var anonymous = api.CreateApiClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/auth/me", created.Token)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/tokens", created.Token)).StatusCode);
    }

    [Fact]
    public async Task OnlyTheSaveEndpoint_AcceptsApiTokens()
    {
        await using var api = await LecternApiFactory.StartAsync(database);

        var acceptingTokens = api.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetOrderedMetadata<IAuthorizeData>().Any(a =>
                a.Policy == AuthSetup.SaveApiPolicy || (a.AuthenticationSchemes?.Contains(ApiTokenAuthenticationHandler.SchemeName, StringComparison.Ordinal) ?? false)))
            .Select(e => $"{string.Join(',', e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? [])} {e.RoutePattern.RawText}");

        Assert.Equal(["POST /api/articles/"], acceptingTokens);
    }

    [Fact]
    public async Task UsersCannotSeeOrRevokeEachOthersTokens()
    {
        await using var api = await LecternApiFactory.StartAsync(database, new() { ["Auth:RegistrationEnabled"] = "true" });
        using var alice = await api.CreateSignedInClientAsync("alice");
        using var bob = await api.CreateSignedInClientAsync("bob");
        var alicesToken = await CreateTokenAsync(alice, "alice-only");

        var bobsList = await ApiClient.ReadAsync<List<TokenEndpoints.TokenResponse>>(await bob.GetAsync("/api/tokens"));
        var bobRevokes = await bob.DeleteAsync($"/api/tokens/{alicesToken.Id}");

        Assert.Empty(bobsList);
        Assert.Equal(HttpStatusCode.NotFound, bobRevokes.StatusCode);
        Assert.Single(await ApiClient.ReadAsync<List<TokenEndpoints.TokenResponse>>(await alice.GetAsync("/api/tokens")));
    }

    private static async Task<TokenEndpoints.CreatedTokenResponse> CreateTokenAsync(ApiClient client, string name) =>
        await ApiClient.ReadAsync<TokenEndpoints.CreatedTokenResponse>(
            await client.PostAsync("/api/tokens", new TokenEndpoints.CreateTokenRequest(name)));
}
