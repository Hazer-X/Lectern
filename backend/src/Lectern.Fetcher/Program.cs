using Grpc.Health.V1;
using Grpc.HealthCheck;
using Lectern.Fetcher.Grpc;
using Lectern.Fetcher.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

// gRPC without TLS (inside the Docker network) needs HTTP/2 with prior knowledge, which Kestrel only offers on
// HTTP/2-only endpoints.
builder.WebHost.ConfigureKestrel(kestrel => kestrel.ConfigureEndpointDefaults(endpoint => endpoint.Protocols = HttpProtocols.Http2));

builder.Services.AddGrpc();
builder.Services.AddHealthChecks();
builder.Services.Configure<FetcherOptions>(builder.Configuration.GetSection("Fetcher"));
builder.Services.AddSingleton<IDnsResolver, SystemDnsResolver>();
builder.Services.AddSingleton<CheckedAddressConnector>(SafeConnector.ConnectSocket);
builder.Services.AddSingleton(services => new SafeHttpClient(
    services.GetRequiredService<IOptions<FetcherOptions>>().Value,
    services.GetRequiredService<IDnsResolver>(),
    services.GetRequiredService<CheckedAddressConnector>()));
builder.Services.AddSingleton<HealthServiceImpl>();

var app = builder.Build();

app.Services.GetRequiredService<HealthServiceImpl>().SetStatus(string.Empty, HealthCheckResponse.Types.ServingStatus.Serving);
app.MapGrpcService<FetcherService>();
app.MapGrpcService<HealthServiceImpl>();
app.MapHealthChecks("/healthz");

app.Run();
