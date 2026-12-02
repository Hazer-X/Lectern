using System.Net;
using Lectern.Api.Features.Auth;
using Lectern.Api.Tests.Api;
using Lectern.Api.Tests.Data;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace Lectern.Api.Tests.Auth;

public sealed class OidcTests(MariaDbFixture database)
{
    private const string AuthorizationEndpoint = "https://sso.example/authorize";

    private static Dictionary<string, string> OidcSettings(bool registrationEnabled = false) => new()
    {
        ["Auth:Oidc:Authority"] = "https://sso.example",
        ["Auth:Oidc:ClientId"] = "lectern",
        ["Auth:Oidc:ClientSecret"] = "test-secret",
        ["Auth:Oidc:DisplayName"] = "Example SSO",
        ["Auth:RegistrationEnabled"] = registrationEnabled ? "true" : "false",
    };

    [Fact]
    public async Task WithoutConfiguration_SingleSignOnIsOff()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var client = api.CreateApiClient();

        var options = await ApiClient.ReadAsync<AuthEndpoints.AuthOptionsResponse>(await client.GetAsync("/api/auth/options"));

        Assert.Null(options.Oidc);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/auth/oidc/login")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(OidcEndpoints.CompletePath)).StatusCode);
    }

    [Fact]
    public async Task WithConfiguration_LoginRedirectsToTheProviderUsingCodeFlowWithPkce()
    {
        await using var api = await LecternApiFactory.StartAsync(database, OidcSettings(), services =>
            services.Configure<OpenIdConnectOptions>(OidcEndpoints.Scheme, options =>
                options.Configuration = new OpenIdConnectConfiguration { Issuer = "https://sso.example", AuthorizationEndpoint = AuthorizationEndpoint }));
        using var client = api.CreateApiClient();

        var options = await ApiClient.ReadAsync<AuthEndpoints.AuthOptionsResponse>(await client.GetAsync("/api/auth/options"));
        var login = await client.GetAsync("/api/auth/oidc/login?returnTo=/articles");

        Assert.Equal("Example SSO", options.Oidc?.DisplayName);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        var location = login.Headers.Location!.ToString();
        Assert.StartsWith(AuthorizationEndpoint + "?", location, StringComparison.Ordinal);
        Assert.Contains("response_type=code", location, StringComparison.Ordinal);
        Assert.Contains("code_challenge_method=S256", location, StringComparison.Ordinal);
        Assert.Contains("client_id=lectern", location, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FirstSingleSignOnUser_IsCreatedAsAdmin_SignedIn_AndSentToReturnTo()
    {
        await using var api = await LecternApiFactory.StartAsync(database, OidcSettings());
        using var client = api.CreateApiClient();

        var complete = await CompleteAsync(client, sub: "provider-1", name: "alice", returnTo: "/articles");

        Assert.Equal("/articles", complete.Headers.Location?.ToString());
        var me = await ApiClient.ReadAsync<AuthEndpoints.UserResponse>(await client.GetAsync("/api/auth/me"));
        Assert.Equal("alice", me.UserName);
        Assert.True(me.IsAdmin);
    }

    [Fact]
    public async Task ReturningSingleSignOnUser_SignsIntoTheSameAccount()
    {
        await using var api = await LecternApiFactory.StartAsync(database, OidcSettings());
        using var first = api.CreateApiClient();
        using var second = api.CreateApiClient();

        await CompleteAsync(first, sub: "provider-1", name: "alice");
        await CompleteAsync(second, sub: "provider-1", name: "alice");

        var firstMe = await ApiClient.ReadAsync<AuthEndpoints.UserResponse>(await first.GetAsync("/api/auth/me"));
        var secondMe = await ApiClient.ReadAsync<AuthEndpoints.UserResponse>(await second.GetAsync("/api/auth/me"));
        Assert.Equal(firstMe.Id, secondMe.Id);
        await using var db = MariaDbFixture.CreateContext(api.ConnectionString, userId: null);
        Assert.Equal(1, await db.Users.CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task NewSingleSignOnUser_WhenRegistrationIsClosed_IsRefused()
    {
        await using var api = await LecternApiFactory.StartAsync(database, OidcSettings());
        using var _ = await api.CreateSignedInClientAsync("admin");
        using var client = api.CreateApiClient();

        var complete = await CompleteAsync(client, sub: "stranger", name: "stranger");

        Assert.Equal("/login?error=registration-closed", complete.Headers.Location?.ToString());
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task SingleSignOn_NeverTakesOverALocalAccountWithTheSameName()
    {
        await using var api = await LecternApiFactory.StartAsync(database, OidcSettings(registrationEnabled: true));
        using var localAlice = await api.CreateSignedInClientAsync("alice");
        using var ssoClient = api.CreateApiClient();

        await CompleteAsync(ssoClient, sub: "someone-else", name: "alice");

        var local = await ApiClient.ReadAsync<AuthEndpoints.UserResponse>(await localAlice.GetAsync("/api/auth/me"));
        var sso = await ApiClient.ReadAsync<AuthEndpoints.UserResponse>(await ssoClient.GetAsync("/api/auth/me"));
        Assert.NotEqual(local.Id, sso.Id);
        Assert.StartsWith("alice-", sso.UserName, StringComparison.Ordinal);
        Assert.False(sso.IsAdmin);
    }

    [Theory]
    [InlineData("//evil.example")]
    [InlineData("https://evil.example")]
    [InlineData("/\\evil.example")]
    public async Task UnsafeReturnTo_GoesHomeInstead(string returnTo)
    {
        await using var api = await LecternApiFactory.StartAsync(database, OidcSettings());
        using var client = api.CreateApiClient();

        var complete = await CompleteAsync(client, sub: "provider-1", name: "alice", returnTo: returnTo);

        Assert.Equal("/", complete.Headers.Location?.ToString());
    }

    [Fact]
    public async Task CompleteWithoutAProviderAnswer_ReportsFailure()
    {
        await using var api = await LecternApiFactory.StartAsync(database, OidcSettings());
        using var client = api.CreateApiClient();

        var complete = await client.GetAsync(OidcEndpoints.CompletePath);

        Assert.Equal("/login?error=sso-failed", complete.Headers.Location?.ToString());
    }

    [Fact]
    public async Task PasswordGuesses_DoNotLockASingleSignOnUserOut()
    {
        await using var api = await LecternApiFactory.StartAsync(database, OidcSettings());
        using var ssoClient = api.CreateApiClient();
        await CompleteAsync(ssoClient, sub: "provider-1", name: "alice");
        using var attacker = api.CreateApiClient();

        for (var attempt = 0; attempt < 6; attempt++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await attacker.LoginAsync("alice", "guess " + attempt)).StatusCode);
        }

        using var later = api.CreateApiClient();
        var complete = await CompleteAsync(later, sub: "provider-1", name: "alice");
        Assert.Equal("/", complete.Headers.Location?.ToString());
        Assert.Equal(HttpStatusCode.OK, (await later.GetAsync("/api/auth/me")).StatusCode);
    }

    [Theory]
    [InlineData("/signin-oidc?error=access_denied&state=not-ours")]
    [InlineData("/signin-oidc?code=abc&state=not-ours")]
    public async Task ProviderCallbackThatFails_RedirectsToLoginInsteadOfAnError(string callback)
    {
        await using var api = await LecternApiFactory.StartAsync(database, OidcSettings(), services =>
            services.Configure<OpenIdConnectOptions>(OidcEndpoints.Scheme, options =>
                options.Configuration = new OpenIdConnectConfiguration { Issuer = "https://sso.example", AuthorizationEndpoint = AuthorizationEndpoint }));
        using var client = api.CreateApiClient();

        var response = await client.GetAsync(callback);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/login?error=sso-failed", response.Headers.Location?.ToString());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RememberMe_ControlsWhetherTheSingleSignOnCookiePersists(bool rememberMe)
    {
        await using var api = await LecternApiFactory.StartAsync(database, OidcSettings());
        using var first = api.CreateApiClient();
        using var returning = api.CreateApiClient();

        var created = await CompleteAsync(first, sub: "provider-1", name: "alice", rememberMe: rememberMe);
        var signedIn = await CompleteAsync(returning, sub: "provider-1", name: "alice", rememberMe: rememberMe);

        foreach (var response in new[] { created, signedIn })
        {
            var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), c => c.StartsWith("lectern.auth=", StringComparison.Ordinal));
            Assert.Equal(rememberMe, cookie.Contains("expires=", StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>Simulates the provider round-trip, then calls the real completion endpoint.</summary>
    private static async Task<HttpResponseMessage> CompleteAsync(
        ApiClient client, string sub, string name, string returnTo = "/", bool rememberMe = false)
    {
        await client.GetAsync($"{LecternApiFactory.ExternalLoginProbePath}?sub={sub}&name={name}");
        var query = $"returnTo={Uri.EscapeDataString(returnTo)}{(rememberMe ? "&rememberMe=true" : "")}";
        var response = await client.GetAsync($"{OidcEndpoints.CompletePath}?{query}");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        return response;
    }
}
