using System.Data.Common;
using System.Net;
using Lectern.Api.Data;
using Lectern.Api.Tests.Api;
using Lectern.Api.Tests.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Lectern.Api.Tests;

public sealed class SecurityHeadersTests(MariaDbFixture database)
{
    [Theory]
    [InlineData("/api/auth/options", HttpStatusCode.OK)]
    [InlineData("/api/articles", HttpStatusCode.Unauthorized)]
    [InlineData("/healthz", HttpStatusCode.OK)]
    public async Task EveryResponse_CarriesTheSecurityHeaders(string path, HttpStatusCode expectedStatus)
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var client = api.CreateApiClient();

        var response = await client.GetAsync(path);

        Assert.Equal(expectedStatus, response.StatusCode);
        AssertSecurityHeaders(response);
    }

    [Fact]
    public async Task AServerError_StillCarriesTheSecurityHeaders()
    {
        await using var api = await LecternApiFactory.StartAsync(
            database,
            configureServices: services => services.ConfigureDbContext<LecternDbContext>(o => o.AddInterceptors(new FailSettingsQueries())));
        using var alice = await api.CreateSignedInClientAsync("alice");

        var response = await alice.GetAsync("/api/settings");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        AssertSecurityHeaders(response);
    }

    [Theory]
    [InlineData("script-src 'self';")]
    [InlineData("style-src 'self';")]
    [InlineData("object-src 'none'")]
    [InlineData("base-uri 'none'")]
    [InlineData("frame-ancestors 'none'")]
    public void ThePolicy_AllowsNoInlineScriptsPluginsOrFraming(string directive) =>
        Assert.Contains(directive, SecurityHeaders.ContentSecurityPolicy, StringComparison.Ordinal);

    private static void AssertSecurityHeaders(HttpResponseMessage response)
    {
        Assert.Equal(SecurityHeaders.ContentSecurityPolicy, Assert.Single(response.Headers.GetValues("Content-Security-Policy")));
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("DENY", Assert.Single(response.Headers.GetValues("X-Frame-Options")));
        Assert.Equal("no-referrer", Assert.Single(response.Headers.GetValues("Referrer-Policy")));
    }

    /// <summary>Makes reading the settings fail like a lost database connection would.</summary>
    private sealed class FailSettingsQueries : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default) =>
            command.CommandText.Contains("`UserSettings`", StringComparison.Ordinal)
                ? throw new InvalidOperationException("Simulated database failure.")
                : ValueTask.FromResult(result);
    }
}
