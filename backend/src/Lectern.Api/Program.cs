using Lectern.Api.Data;
using Lectern.Api.Features.Auth;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddHealthChecks();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpContextCurrentUser>();
builder.Services.AddLecternDatabase();

var app = builder.Build();

// Unhandled errors become a ProblemDetails response; stack traces are never returned outside Development.
app.UseExceptionHandler();
app.UseStatusCodePages();

// Liveness: the process is up. /readyz (database + Fetcher) arrives with M4.
app.MapHealthChecks("/healthz");

app.Run();
