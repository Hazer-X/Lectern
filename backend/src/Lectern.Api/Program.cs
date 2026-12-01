using Lectern.Api.Data;
using Lectern.Api.Features.Auth;
using Lectern.Api.Features.Tokens;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddHealthChecks();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpContextCurrentUser>();
builder.Services.AddLecternDatabase();
builder.Services.AddLecternAuth(builder.Configuration, builder.Environment);

var app = builder.Build();

// Unhandled errors become a ProblemDetails response; stack traces are never returned outside Development.
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseLecternAuth();

// Liveness: the process is up. /readyz (database + Fetcher) arrives with M4.
app.MapHealthChecks("/healthz").AllowAnonymous();
app.MapAuthEndpoints();
app.MapTokenEndpoints();

app.Run();
