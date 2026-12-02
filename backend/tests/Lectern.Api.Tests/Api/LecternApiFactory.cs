using System.Security.Claims;
using Lectern.Api.Data;
using Lectern.Api.Features.Auth;
using Lectern.Api.Tests.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;

namespace Lectern.Api.Tests.Api;

/// <summary>The real Api, in memory, on its own empty database.</summary>
public sealed class LecternApiFactory : WebApplicationFactory<Program>
{
    public const string TestPassword = "correct horse battery";

    /// <summary>
    /// Test-only path that does what the OIDC handler does after a successful provider round-trip: puts the
    /// provider's identity (<c>?sub=</c>, <c>&amp;name=</c>) into Identity's external cookie.
    /// </summary>
    public const string ExternalLoginProbePath = "/__test/external-login";

    private readonly Dictionary<string, string> _settings;
    private readonly Action<IServiceCollection> _configureServices;
    private readonly Action<IWebHostBuilder> _configureWebHost;

    private LecternApiFactory(
        string connectionString,
        Dictionary<string, string> settings,
        Action<IServiceCollection> configureServices,
        Action<IWebHostBuilder> configureWebHost)
    {
        _settings = new Dictionary<string, string>
        {
            [$"ConnectionStrings:{DatabaseSetup.ConnectionStringName}"] = connectionString,
            // High by default so tests don't trip the login rate limit; RateLimitTests lowers it.
            ["Auth:AttemptsPerMinute"] = "1000",
            // Off by default so saved articles stay Pending; FetchQueueWorkerTests turns it on with a fake Fetcher.
            ["FetchQueue:Enabled"] = "false",
        };
        foreach (var (key, value) in settings)
        {
            _settings[key] = value;
        }

        _configureServices = configureServices;
        _configureWebHost = configureWebHost;
        ConnectionString = connectionString;
    }

    public string ConnectionString { get; }

    public static async Task<LecternApiFactory> StartAsync(
        MariaDbFixture database,
        Dictionary<string, string>? settings = null,
        Action<IServiceCollection>? configureServices = null,
        Action<IWebHostBuilder>? configureWebHost = null) =>
        new(await database.CreateMigratedDatabaseAsync(), settings ?? [], configureServices ?? (_ => { }), configureWebHost ?? (_ => { }));

    public static LecternApiFactory StartOnDatabase(
        string connectionString,
        Dictionary<string, string>? settings = null,
        Action<IServiceCollection>? configureServices = null,
        Action<IWebHostBuilder>? configureWebHost = null) =>
        new(connectionString, settings ?? [], configureServices ?? (_ => { }), configureWebHost ?? (_ => { }));

    /// <summary>
    /// Also closes the pooled connections to this test's database. Every test has its own database, so its pool is
    /// never used again, and idle connections left in it pile up until MariaDB refuses new ones.
    /// </summary>
    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        // The provider adds its own options to the connection string, so the pool is found through a connection it made.
        await using var db = MariaDbFixture.CreateContext(ConnectionString, userId: null);
        await MySqlConnection.ClearPoolAsync((MySqlConnection)db.Database.GetDbConnection());
    }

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
        _configureWebHost(builder);
    }

    private ApiClient CreateApiClient(Uri baseAddress) =>
        new(CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = baseAddress, AllowAutoRedirect = false }));

    /// <summary>Test-only endpoints, in front of the app's own pipeline.</summary>
    private sealed class TestProbesStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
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
