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

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseLecternAuth();

app.MapHealthChecks("/healthz").AllowAnonymous();
app.MapAuthEndpoints();
app.MapOidcEndpoints();
app.MapTokenEndpoints();

app.Run();
