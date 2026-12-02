using System.Net;
using System.Net.Http.Json;
using Lectern.Api.Features.Auth;
using Microsoft.AspNetCore.Mvc;
using Lectern.Api.Tests.Api;
using Lectern.Api.Tests.Data;

namespace Lectern.Api.Tests.Auth;

public sealed class AuthTests(MariaDbFixture database)
{
    private const string Password = LecternApiFactory.TestPassword;
    private const string RegistrationEnabled = "Auth:RegistrationEnabled";

    [Fact]
    public async Task FirstUser_BecomesAdmin_ThenRegistrationIsClosed()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = api.CreateApiClient();
        using var bob = api.CreateApiClient();

        var first = await ApiClient.ReadAsync<AuthEndpoints.UserResponse>(await alice.RegisterAsync("alice", Password));
        var second = await bob.RegisterAsync("bob", Password);

        Assert.True(first.IsAdmin);
        Assert.Equal(HttpStatusCode.Forbidden, second.StatusCode);
    }

    [Fact]
    public async Task Options_ShowRegistrationOpenOnlyUntilTheFirstUser()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var client = api.CreateApiClient();

        var before = await ApiClient.ReadAsync<AuthEndpoints.AuthOptionsResponse>(await client.GetAsync("/api/auth/options"));
        await RegisterAsync(api, "alice");
        var after = await ApiClient.ReadAsync<AuthEndpoints.AuthOptionsResponse>(await client.GetAsync("/api/auth/options"));

        Assert.True(before.RegistrationOpen);
        Assert.False(after.RegistrationOpen);
    }

    [Fact]
    public async Task LaterUser_CanRegisterWhenEnabled_AndIsNotAdmin()
    {
        await using var api = await LecternApiFactory.StartAsync(database, new() { [RegistrationEnabled] = "true" });
        using var alice = api.CreateApiClient();
        using var bob = api.CreateApiClient();
        await alice.RegisterAsync("alice", Password);

        var second = await ApiClient.ReadAsync<AuthEndpoints.UserResponse>(await bob.RegisterAsync("bob", Password));

        Assert.False(second.IsAdmin);
    }

    [Fact]
    public async Task Register_WithShortPassword_IsRejected()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var client = api.CreateApiClient();

        var response = await client.RegisterAsync("alice", "short");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Me_WithoutSignIn_Returns401NotARedirect()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var client = api.CreateApiClient();

        var response = await client.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_WithRightPassword_SignsIn_AndLogoutSignsOut()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        await RegisterAsync(api, "alice");
        using var client = api.CreateApiClient();

        Assert.Equal(HttpStatusCode.OK, (await client.LoginAsync("alice", Password)).StatusCode);
        var me = await ApiClient.ReadAsync<AuthEndpoints.UserResponse>(await client.GetAsync("/api/auth/me"));
        Assert.Equal("alice", me.UserName);

        var logout = await client.PostAsync("/api/auth/logout");
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal("\"cache\"", Assert.Single(logout.Headers.GetValues("Clear-Site-Data")));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Login_WithWrongPasswordOrUnknownUser_GivesTheSameAnswer()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        await RegisterAsync(api, "alice");
        using var client = api.CreateApiClient();

        var wrongPassword = await client.LoginAsync("alice", "not the password");
        var unknownUser = await client.LoginAsync("nobody", Password);

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownUser.StatusCode);
        Assert.Equal(await TitleAsync(wrongPassword), await TitleAsync(unknownUser));
    }

    [Fact]
    public async Task Login_LocksTheAccountAfterFiveWrongPasswords()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        await RegisterAsync(api, "alice");
        using var client = api.CreateApiClient();

        for (var attempt = 0; attempt < 5; attempt++)
        {
            await client.LoginAsync("alice", "not the password");
        }

        var rightPassword = await client.LoginAsync("alice", Password);

        Assert.Equal(HttpStatusCode.Unauthorized, rightPassword.StatusCode);
    }

    [Fact]
    public async Task Development_OverPlainHttp_CanRegister()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var client = api.CreatePlainHttpApiClient();

        var response = await client.RegisterAsync("alice", Password);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task AuthCookie_IsHttpOnlySecureAndSameSiteLax()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        await RegisterAsync(api, "alice");
        using var client = api.CreateApiClient();

        var response = await client.LoginAsync("alice", Password);

        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), c => c.StartsWith("lectern.auth=", StringComparison.Ordinal));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=lax", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task StateChangingRequests_WithoutAntiforgeryToken_AreRejected()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        await RegisterAsync(api, "alice");
        using var client = api.CreateApiClient();

        var login = await client.PostWithoutAntiforgeryAsync("/api/auth/login", new AuthEndpoints.LoginRequest("alice", Password, false));
        Assert.Equal(HttpStatusCode.BadRequest, login.StatusCode);
        var problem = await login.Content.ReadFromJsonAsync<ProblemDetails>(TestContext.Current.CancellationToken);
        Assert.Equal(AntiforgeryValidationMiddleware.ProblemType, problem?.Type);

        await client.LoginAsync("alice", Password);
        var logout = await client.PostWithoutAntiforgeryAsync("/api/auth/logout");
        Assert.Equal(HttpStatusCode.BadRequest, logout.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/me")).StatusCode);
    }

    private static async Task<string?> TitleAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ProblemDetails>(TestContext.Current.CancellationToken))?.Title;

    private static async Task RegisterAsync(LecternApiFactory api, string userName)
    {
        using var _ = await api.CreateSignedInClientAsync(userName);
    }
}
