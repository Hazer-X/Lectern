using System.Net;
using System.Net.Http.Json;
using Lectern.Api.Features.Auth;
using Lectern.Api.Tests.Api;
using Lectern.Api.Tests.Data;
using Microsoft.AspNetCore.Hosting;

namespace Lectern.Api.Tests;

/// <summary>Production hosting behaviour: reverse-proxy forwarded headers, HSTS, SPA fallback, startup migrations, DataProtection keys and CLI password reset.</summary>
public sealed class HostingTests(MariaDbFixture database)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Production_BehindTlsReverseProxy_SetsSecureCookiesHstsAndPerClientRateLimits()
    {
        await using var api = await LecternApiFactory.StartAsync(
            database,
            settings: new()
            {
                ["ForwardedHeaders:TrustAllProxies"] = "true",
                ["Auth:AttemptsPerMinute"] = "1",
            },
            configureWebHost: webHost => webHost.UseEnvironment("Production"));

        // Simulate a TLS reverse proxy: the browser holds Secure cookies over HTTPS, and the proxy forwards them
        // to the backend over plain HTTP together with X-Forwarded-Proto and X-Forwarded-For.
        using var clientA = api.CreateClient(new() { BaseAddress = new Uri("http://lectern.example"), AllowAutoRedirect = false, HandleCookies = false });
        clientA.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");
        clientA.DefaultRequestHeaders.Add("X-Forwarded-For", "203.0.113.10");

        var (csrfTokenA, csrfCookieA) = await GetAntiforgeryAsync(clientA);

        using var register = new HttpRequestMessage(HttpMethod.Post, "/api/auth/register")
        {
            Content = JsonContent.Create(new AuthEndpoints.RegisterRequest("alice", LecternApiFactory.TestPassword)),
        };
        register.Headers.Add(AntiforgeryValidationMiddleware.HeaderName, csrfTokenA);
        register.Headers.Add("Cookie", csrfCookieA);
        var registerResponse = await clientA.SendAsync(register, Ct);

        Assert.Equal(HttpStatusCode.OK, registerResponse.StatusCode);
        Assert.True(registerResponse.Headers.Contains("Strict-Transport-Security"));
        var authCookie = Assert.Single(
            registerResponse.Headers.GetValues("Set-Cookie"),
            c => c.StartsWith("lectern.auth=", StringComparison.Ordinal));
        Assert.Contains("secure", authCookie, StringComparison.OrdinalIgnoreCase);

        // Client A has used its 1/min auth budget; a second attempt from 203.0.113.10 is rate-limited.
        using var secondFromA = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(new AuthEndpoints.LoginRequest("alice", "wrong password", false)),
        };
        secondFromA.Headers.Add(AntiforgeryValidationMiddleware.HeaderName, csrfTokenA);
        secondFromA.Headers.Add("Cookie", csrfCookieA);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await clientA.SendAsync(secondFromA, Ct)).StatusCode);

        // Client B arrives with a different X-Forwarded-For IP and has its own independent rate-limit bucket.
        using var clientB = api.CreateClient(new() { BaseAddress = new Uri("http://lectern.example"), AllowAutoRedirect = false, HandleCookies = false });
        clientB.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");
        clientB.DefaultRequestHeaders.Add("X-Forwarded-For", "203.0.113.20");
        var (csrfTokenB, csrfCookieB) = await GetAntiforgeryAsync(clientB);
        using var loginFromB = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(new AuthEndpoints.LoginRequest("alice", LecternApiFactory.TestPassword, false)),
        };
        loginFromB.Headers.Add(AntiforgeryValidationMiddleware.HeaderName, csrfTokenB);
        loginFromB.Headers.Add("Cookie", csrfCookieB);
        Assert.Equal(HttpStatusCode.OK, (await clientB.SendAsync(loginFromB, Ct)).StatusCode);
    }

    private static async Task<(string Token, string CookieHeader)> GetAntiforgeryAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/auth/antiforgery", Ct);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<AuthEndpoints.AntiforgeryTokenResponse>(Ct);
        var setCookie = Assert.Single(
            response.Headers.GetValues("Set-Cookie"),
            c => c.StartsWith("lectern.af=", StringComparison.Ordinal));
        Assert.Contains("secure", setCookie, StringComparison.OrdinalIgnoreCase);
        return (body!.Token, setCookie.Split(';', 2)[0]);
    }

    [Fact]
    public async Task BuiltSpa_ServesStaticAssetsAndFallback_WhileUnknownApiPathsStayProtected()
    {
        var webRoot = Directory.CreateTempSubdirectory("lectern-spa-test");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(webRoot.FullName, "index.html"), "<!doctype html><div id=\"root\"></div>", Ct);
            await File.WriteAllTextAsync(Path.Combine(webRoot.FullName, "sw.js"), "// sw", Ct);
            var assetsDir = Directory.CreateDirectory(Path.Combine(webRoot.FullName, "assets"));
            await File.WriteAllTextAsync(Path.Combine(assetsDir.FullName, "app-1234.js"), "console.log('ok');", Ct);

            await using var api = await LecternApiFactory.StartAsync(
                database,
                configureWebHost: webHost => webHost.UseWebRoot(webRoot.FullName));

            using var anon = api.CreateApiClient();

            var root = await anon.GetAsync("/");
            Assert.Equal(HttpStatusCode.OK, root.StatusCode);
            Assert.Equal("text/html", root.Content.Headers.ContentType?.MediaType);
            Assert.Equal("no-cache", root.Headers.CacheControl?.ToString());
            Assert.Equal(SecurityHeaders.ContentSecurityPolicy, Assert.Single(root.Headers.GetValues("Content-Security-Policy")));

            var clientRoute = await anon.GetAsync("/articles/42");
            Assert.Equal(HttpStatusCode.OK, clientRoute.StatusCode);
            Assert.Contains("id=\"root\"", await clientRoute.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
            Assert.Equal("no-cache", clientRoute.Headers.CacheControl?.ToString());

            var asset = await anon.GetAsync("/assets/app-1234.js");
            Assert.Equal(HttpStatusCode.OK, asset.StatusCode);
            Assert.Contains("immutable", asset.Headers.CacheControl?.ToString() ?? "", StringComparison.Ordinal);

            var sw = await anon.GetAsync("/sw.js");
            Assert.Equal(HttpStatusCode.OK, sw.StatusCode);
            Assert.Equal("no-cache", sw.Headers.CacheControl?.ToString());

            // Unknown /api/* paths must never fall through to index.html.
            Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/does-not-exist")).StatusCode);
            using var alice = await api.CreateSignedInClientAsync("alice");
            Assert.Equal(HttpStatusCode.NotFound, (await alice.GetAsync("/api/does-not-exist")).StatusCode);
        }
        finally
        {
            webRoot.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task StartupMigrationsAndDataProtectionKeys_WorkWhenConfigured()
    {
        var keysDir = Directory.CreateTempSubdirectory("lectern-keys-test");
        try
        {
            var connectionString = database.CreateDatabaseConnectionString();
            await using var api = LecternApiFactory.StartOnDatabase(
                connectionString,
                settings: new()
                {
                    ["Database:MigrateOnStartup"] = "true",
                    ["DataProtection:KeysPath"] = keysDir.FullName,
                });

            using var alice = await api.CreateSignedInClientAsync("alice");
            Assert.Equal(HttpStatusCode.OK, (await alice.GetAsync("/api/auth/me")).StatusCode);
            Assert.NotEmpty(keysDir.GetFiles("key-*.xml"));
        }
        finally
        {
            keysDir.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task ResetPasswordCommand_UpdatesPasswordClearsLockoutAndRejectsInvalidInput()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using (var _ = await api.CreateSignedInClientAsync("alice"))
        {
        }

        // Lock Alice out with 5 wrong passwords.
        using var client = api.CreateApiClient();
        for (var attempt = 0; attempt < 5; attempt++)
        {
            await client.LoginAsync("alice", "wrong password");
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.LoginAsync("alice", LecternApiFactory.TestPassword)).StatusCode);

        // Unknown user and short password fail without breaking the account.
        Assert.False((await CliCommands.ResetPasswordAsync(api.Services, "nobody", "a brand new password")).Succeeded);
        Assert.False((await CliCommands.ResetPasswordAsync(api.Services, "alice", "short")).Succeeded);

        // Valid reset unlocks the account and replaces the password.
        const string newPassword = "a brand new password";
        var reset = await CliCommands.ResetPasswordAsync(api.Services, "alice", newPassword);
        Assert.True(reset.Succeeded, reset.Message);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.LoginAsync("alice", LecternApiFactory.TestPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.LoginAsync("alice", newPassword)).StatusCode);
    }
}
