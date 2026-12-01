var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddHealthChecks();

var app = builder.Build();

// Unhandled errors become a ProblemDetails response; stack traces are never returned outside Development.
app.UseExceptionHandler();
app.UseStatusCodePages();

// Liveness: the process is up. /readyz (database + Fetcher) arrives with M2/M4.
app.MapHealthChecks("/healthz");

app.Run();
