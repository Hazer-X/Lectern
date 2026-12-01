var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHealthChecks();

var app = builder.Build();

// Liveness only for now. The gRPC Fetch service and gRPC health checks arrive in M4.
app.MapHealthChecks("/healthz");

app.Run();
