using System.Globalization;
using System.Net;
using Grpc.Core;
using Grpc.Health.V1;
using Grpc.HealthCheck;
using Grpc.Net.Client;
using Lectern.Fetcher.Grpc;
using Lectern.Fetcher.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Options;
using Serilog;
using Serilog.Events;
using Serilog.Formatting.Compact;

if (args.Length == 1 && args[0] == "--healthcheck")
{
    return await RunHealthCheckAsync();
}

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSerilog((_, logger) => logger
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
    .MinimumLevel.Override("System.Net.Http.HttpClient", LogEventLevel.Warning)
    .ReadFrom.Configuration(builder.Configuration)
    .Enrich.FromLogContext()
    .WriteTo.Console(new RenderedCompactJsonFormatter()));

var sentryDsn = builder.Configuration["Sentry:Dsn"];
if (!string.IsNullOrWhiteSpace(sentryDsn))
{
    builder.WebHost.UseSentry(options =>
    {
        options.Dsn = sentryDsn;
        options.SendDefaultPii = false;
        options.ServerName = string.Empty;
    });
}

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

await app.RunAsync();
return 0;

static async Task<int> RunHealthCheckAsync()
{
    try
    {
        var port = 8080;
        var ports = Environment.GetEnvironmentVariable("ASPNETCORE_HTTP_PORTS");
        if (!string.IsNullOrWhiteSpace(ports))
        {
            var first = ports.Split(';', StringSplitOptions.RemoveEmptyEntries)[0];
            if (int.TryParse(first, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed))
            {
                port = parsed;
            }
        }

        using var handler = new SocketsHttpHandler { EnableMultipleHttp2Connections = false };
        using var http = new HttpClient(handler)
        {
            DefaultRequestVersion = HttpVersion.Version20,
            DefaultVersionPolicy = HttpVersionPolicy.RequestVersionExact,
        };
        using var channel = GrpcChannel.ForAddress(
            new Uri($"http://127.0.0.1:{port}"),
            new GrpcChannelOptions { HttpClient = http });
        var client = new Grpc.Health.V1.Health.HealthClient(channel);
        var reply = await client.CheckAsync(new HealthCheckRequest(), deadline: DateTime.UtcNow.AddSeconds(3));
        return reply.Status == HealthCheckResponse.Types.ServingStatus.Serving ? 0 : 1;
    }
    catch (RpcException)
    {
        return 1;
    }
    catch (HttpRequestException)
    {
        return 1;
    }
}
