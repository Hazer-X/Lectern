using System.Security.Claims;
using Lectern.Api.Data;
using Lectern.Api.Features.Tokens;
using Lectern.Api.Tests.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Lectern.Api.Tests.Api;

/// <summary>The real Api, in memory, on its own empty database.</summary>
public sealed class LecternApiFactory : WebApplicationFactory<Program>
{
    /// <summary>Test-only path that reports whether a request authenticates with the API-token scheme.</summary>
    public const string TokenProbePath = "/__test/token-probe";

    private readonly Dictionary<string, string> _settings;

    private LecternApiFactory(string connectionString, Dictionary<string, string> settings)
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

        ConnectionString = connectionString;
    }

    public string ConnectionString { get; }

    public static async Task<LecternApiFactory> StartAsync(MariaDbFixture database, Dictionary<string, string>? settings = null) =>
        new(await database.CreateMigratedDatabaseAsync(), settings ?? []);

    /// <summary>A client with its own cookie jar. HTTPS, because the auth and anti-forgery cookies are Secure-only.</summary>
    public ApiClient CreateApiClient() => CreateApiClient(new Uri("https://localhost"));

    /// <summary>Plain HTTP, like local development behind the Vite proxy. (The factory runs as Development.)</summary>
    public ApiClient CreatePlainHttpApiClient() => CreateApiClient(new Uri("http://localhost"));

    private ApiClient CreateApiClient(Uri baseAddress) =>
        new(CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = baseAddress, AllowAutoRedirect = false }));

    /// <summary>Registers <paramref name="userName"/> with <see cref="TestPassword"/>; the returned client is signed in.</summary>
    public async Task<ApiClient> CreateSignedInClientAsync(string userName)
    {
        var client = CreateApiClient();
        var response = await client.RegisterAsync(userName, TestPassword);
        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
        return client;
    }

    public const string TestPassword = "correct horse battery";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        foreach (var (key, value) in _settings)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureServices(services => services.AddSingleton<IStartupFilter, TokenProbeStartupFilter>());
    }

    /// <summary>
    /// No endpoint accepts API tokens until the save endpoint arrives (M5), so tests reach the token handler through
    /// this probe, in front of the app's own pipeline.
    /// </summary>
    private sealed class TokenProbeStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Map(TokenProbePath, probe => probe.Run(async context =>
            {
                var result = await context.AuthenticateAsync(ApiTokenAuthenticationHandler.SchemeName);
                context.Response.StatusCode = result.Succeeded ? StatusCodes.Status200OK : StatusCodes.Status401Unauthorized;
                await context.Response.WriteAsync(result.Principal?.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty);
            }));
            next(app);
        };
    }
}
