using System.Net;
using Lectern.Api.Data;
using Lectern.Api.Features.Auth;
using Lectern.Api.Features.Tokens;
using Lectern.Api.Tests.Api;
using Lectern.Api.Tests.Data;
using Microsoft.AspNetCore.Authorization;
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
    public async Task ValidToken_Authenticates_AsItsOwner()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");
        var me = await ApiClient.ReadAsync<AuthEndpoints.UserResponse>(await alice.GetAsync("/api/auth/me"));
        var created = await CreateTokenAsync(alice, "phone");
        using var anonymous = api.CreateApiClient();

        var probe = await anonymous.GetAsync(LecternApiFactory.TokenProbePath, bearerToken: created.Token);

        Assert.Equal(HttpStatusCode.OK, probe.StatusCode);
        Assert.Equal(me.Id.ToString(), await probe.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task RevokedOrUnknownToken_DoesNotAuthenticate()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");
        var created = await CreateTokenAsync(alice, "old");
        using var anonymous = api.CreateApiClient();

        Assert.Equal(HttpStatusCode.NoContent, (await alice.DeleteAsync($"/api/tokens/{created.Id}")).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(LecternApiFactory.TokenProbePath, created.Token)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(LecternApiFactory.TokenProbePath, "lec_made-up")).StatusCode);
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
    public async Task NoEndpoint_AcceptsApiTokens_UntilTheSaveEndpointExists()
    {
        await using var api = await LecternApiFactory.StartAsync(database);

        var acceptingTokens = api.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .Where(e => e.Metadata.GetOrderedMetadata<IAuthorizeData>().Any(a =>
                a.Policy == AuthSetup.SaveApiPolicy || (a.AuthenticationSchemes?.Contains(ApiTokenAuthenticationHandler.SchemeName, StringComparison.Ordinal) ?? false)))
            .Select(e => e.DisplayName);

        // M5 adds the save endpoint here, and it must stay the only one.
        Assert.Empty(acceptingTokens);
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
