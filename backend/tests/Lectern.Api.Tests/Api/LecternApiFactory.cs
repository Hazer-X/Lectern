using System.Security.Claims;
using Lectern.Api.Data;
using Lectern.Api.Features.Auth;
using Lectern.Api.Features.Tokens;
using Lectern.Api.Tests.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Lectern.Api.Tests.Api;

/// <summary>The real Api, in memory, on its own empty database.</summary>
public sealed class LecternApiFactory : WebApplicationFactory<Program>
{
    public const string TestPassword = "correct horse battery";

    /// <summary>Test-only path that reports whether a request authenticates with the API-token scheme.</summary>
    public const string TokenProbePath = "/__test/token-probe";

    /// <summary>
    /// Test-only path that does what the OIDC handler does after a successful provider round-trip: puts the
    /// provider's identity (<c>?sub=</c>, <c>&amp;name=</c>) into Identity's external cookie.
    /// </summary>
    public const string ExternalLoginProbePath = "/__test/external-login";

    private readonly Dictionary<string, string> _settings;
    private readonly Action<IServiceCollection> _configureServices;

    private LecternApiFactory(string connectionString, Dictionary<string, string> settings, Action<IServiceCollection> configureServices)
    {
        _settings = new Dictionary<string, string>
        {
            [$"ConnectionStrings:{DatabaseSetup.ConnectionStringName}"] = connectionString,
            // High by default so tests don't trip the login rate limit; RateLimitTests lowers it.
            ["Auth:AttemptsPerMinute"] = "1000",
        };
        foreach (var (key, value) in settings)
        {
            _settings[key] = value;
        }

        _configureServices = configureServices;
        ConnectionString = connectionString;
    }

    public string ConnectionString { get; }

    public static async Task<LecternApiFactory> StartAsync(
        MariaDbFixture database, Dictionary<string, string>? settings = null, Action<IServiceCollection>? configureServices = null) =>
        new(await database.CreateMigratedDatabaseAsync(), settings ?? [], configureServices ?? (_ => { }));

    /// <summary>A client with its own cookie jar. HTTPS, because the auth and anti-forgery cookies are Secure-only.</summary>
    public ApiClient CreateApiClient() => CreateApiClient(new Uri("https://localhost"));

    /// <summary>Plain HTTP, like local development behind the Vite proxy. (The factory runs as Development.)</summary>
    public ApiClient CreatePlainHttpApiClient() => CreateApiClient(new Uri("http://localhost"));

    /// <summary>Registers <paramref name="userName"/> with <see cref="TestPassword"/>; the returned client is signed in.</summary>
    public async Task<ApiClient> CreateSignedInClientAsync(string userName)
    {
        var client = CreateApiClient();
        var response = await client.RegisterAsync(userName, TestPassword);
        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
        return client;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        foreach (var (key, value) in _settings)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureServices(services =>
        {
            services.AddSingleton<IStartupFilter, TestProbesStartupFilter>();
            _configureServices(services);
        });
    }

    private ApiClient CreateApiClient(Uri baseAddress) =>
        new(CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = baseAddress, AllowAutoRedirect = false }));

    /// <summary>Test-only endpoints, in front of the app's own pipeline.</summary>
    private sealed class TestProbesStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Map(TokenProbePath, probe => probe.Run(async context =>
            {
                var result = await context.AuthenticateAsync(ApiTokenAuthenticationHandler.SchemeName);
                context.Response.StatusCode = result.Succeeded ? StatusCodes.Status200OK : StatusCodes.Status401Unauthorized;
                await context.Response.WriteAsync(result.Principal?.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty);
            }));

            // Not app.Map: Map changes PathBase, which would scope the cookie to the probe's path.
            app.Use(async (context, nextMiddleware) =>
            {
                if (context.Request.Path != ExternalLoginProbePath)
                {
                    await nextMiddleware(context);
                    return;
                }

                var identity = new ClaimsIdentity(
                    [
                        new Claim(ClaimTypes.NameIdentifier, context.Request.Query["sub"].ToString()),
                        new Claim("preferred_username", context.Request.Query["name"].ToString()),
                    ],
                    OidcEndpoints.Scheme);
                var properties = new AuthenticationProperties { Items = { ["LoginProvider"] = OidcEndpoints.Scheme } };
                await context.SignInAsync(IdentityConstants.ExternalScheme, new ClaimsPrincipal(identity), properties);
            });

            next(app);
        };
    }
}
