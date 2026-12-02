using System.Text.Json.Serialization;
using Lectern.Api.Data;
using Lectern.Api.Features.Articles;
using Lectern.Api.Features.Auth;
using Lectern.Api.Features.Fetching;
using Lectern.Api.Features.Health;
using Lectern.Api.Features.Tags;
using Lectern.Api.Features.Tokens;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
// A request the framework can't bind (e.g. ?limit=abc) is the client's mistake: answer 400, not 500.
builder.Services.Configure<ExceptionHandlerOptions>(options =>
    options.StatusCodeSelector = error => error is BadHttpRequestException badRequest
        ? badRequest.StatusCode
        : StatusCodes.Status500InternalServerError);
builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<ICurrentUser, HttpContextCurrentUser>();
builder.Services.AddLecternDatabase();
builder.Services.AddLecternAuth(builder.Configuration, builder.Environment);
builder.Services.AddLecternHealth();
builder.Services.AddArticles();
builder.Services.AddFetchQueue();

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseLecternAuth();

app.MapLecternHealth();
app.MapAuthEndpoints();
app.MapOidcEndpoints();
app.MapTokenEndpoints();
app.MapArticleEndpoints();
app.MapTagEndpoints();

app.Run();
