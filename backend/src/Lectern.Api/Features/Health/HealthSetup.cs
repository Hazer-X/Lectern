using Grpc.Core;
using Grpc.Health.V1;
using Lectern.Api.Data;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using FetcherHealthClient = Grpc.Health.V1.Health.HealthClient;

namespace Lectern.Api.Features.Health;

/// <summary>/healthz: the process is up. /readyz: the database and the Fetcher are reachable too.</summary>
public static class HealthSetup
{
    private const string ReadinessTag = "ready";

    public static IServiceCollection AddLecternHealth(this IServiceCollection services)
    {
        services.AddGrpcClient<FetcherHealthClient>((provider, options) =>
            options.Address = new Uri(provider.GetRequiredService<IConfiguration>()["Fetcher:Address"]
                ?? throw new InvalidOperationException("Fetcher:Address is not configured.")));

        services.AddHealthChecks()
            .AddCheck<DatabaseHealthCheck>("database", tags: [ReadinessTag])
            .AddCheck<FetcherHealthCheck>("fetcher", tags: [ReadinessTag]);
        return services;
    }

    public static void MapLecternHealth(this IEndpointRouteBuilder app)
    {
        app.MapHealthChecks("/healthz", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
        app.MapHealthChecks("/readyz", new HealthCheckOptions { Predicate = check => check.Tags.Contains(ReadinessTag) }).AllowAnonymous();
    }
}

public sealed class DatabaseHealthCheck(LecternDbContext db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
        await db.Database.CanConnectAsync(cancellationToken)
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy("The database is unreachable.");
}

/// <summary>Asks the Fetcher's standard gRPC health service whether it is serving.</summary>
public sealed class FetcherHealthCheck(FetcherHealthClient fetcherHealth) : IHealthCheck
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(3);

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            var reply = await fetcherHealth.CheckAsync(
                new HealthCheckRequest(), deadline: DateTime.UtcNow.Add(Timeout), cancellationToken: cancellationToken);
            return reply.Status == HealthCheckResponse.Types.ServingStatus.Serving
                ? HealthCheckResult.Healthy()
                : HealthCheckResult.Unhealthy($"The Fetcher reports {reply.Status}.");
        }
        catch (RpcException error)
        {
            return HealthCheckResult.Unhealthy("The Fetcher is unreachable.", error);
        }
    }
}
