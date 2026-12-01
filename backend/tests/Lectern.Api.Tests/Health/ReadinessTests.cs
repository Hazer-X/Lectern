using System.Net;
using Grpc.Core;
using Grpc.Health.V1;
using Lectern.Api.Tests.Api;
using Lectern.Api.Tests.Data;
using Microsoft.Extensions.DependencyInjection;
using FetcherHealthClient = Grpc.Health.V1.Health.HealthClient;
using ServingStatus = Grpc.Health.V1.HealthCheckResponse.Types.ServingStatus;

namespace Lectern.Api.Tests.Health;

public sealed class ReadinessTests(MariaDbFixture database)
{
    // Nothing listens on port 1, so connections are refused straight away.
    private const string DownAddress = "http://127.0.0.1:1";

    [Fact]
    public async Task Readyz_WhenTheDatabaseAndTheFetcherAreUp_Returns200()
    {
        await using var api = await LecternApiFactory.StartAsync(database, configureServices: FetcherReports(ServingStatus.Serving));

        Assert.Equal(HttpStatusCode.OK, await StatusAsync(api, "/readyz"));
    }

    [Fact]
    public async Task Readyz_WhenTheFetcherIsUnreachable_Returns503()
    {
        await using var api = await LecternApiFactory.StartAsync(database, new() { ["Fetcher:Address"] = DownAddress });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, await StatusAsync(api, "/readyz"));
    }

    [Fact]
    public async Task Readyz_WhenTheFetcherIsNotServing_Returns503()
    {
        await using var api = await LecternApiFactory.StartAsync(database, configureServices: FetcherReports(ServingStatus.NotServing));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, await StatusAsync(api, "/readyz"));
    }

    [Fact]
    public async Task Readyz_WhenTheDatabaseIsUnreachable_Returns503()
    {
        await using var api = await LecternApiFactory.StartAsync(
            database,
            new() { ["ConnectionStrings:Lectern"] = "Server=127.0.0.1;Port=1;Database=lectern;User=lectern;Password=x;Connection Timeout=2" },
            FetcherReports(ServingStatus.Serving));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, await StatusAsync(api, "/readyz"));
    }

    [Fact]
    public async Task Healthz_OnlyMeansTheProcessIsUp()
    {
        await using var api = await LecternApiFactory.StartAsync(
            database,
            new() { ["ConnectionStrings:Lectern"] = "Server=127.0.0.1;Port=1;Database=lectern;User=lectern;Password=x", ["Fetcher:Address"] = DownAddress });

        Assert.Equal(HttpStatusCode.OK, await StatusAsync(api, "/healthz"));
    }

    private static async Task<HttpStatusCode> StatusAsync(LecternApiFactory api, string path)
    {
        using var client = api.CreateApiClient();
        return (await client.GetAsync(path)).StatusCode;
    }

    private static Action<IServiceCollection> FetcherReports(ServingStatus status) =>
        services => services.AddTransient<FetcherHealthClient>(_ => new FakeFetcherHealth(status));

    /// <summary>Answers the Fetcher's gRPC health check without a Fetcher.</summary>
    private sealed class FakeFetcherHealth(ServingStatus status) : FetcherHealthClient
    {
        public override AsyncUnaryCall<HealthCheckResponse> CheckAsync(HealthCheckRequest request, CallOptions options) =>
            new(
                Task.FromResult(new HealthCheckResponse { Status = status }),
                Task.FromResult(new Metadata()),
                () => Status.DefaultSuccess,
                () => [],
                () => { });
    }
}
