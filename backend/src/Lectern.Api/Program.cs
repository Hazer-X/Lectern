using System.Text.Json.Serialization;
using Lectern.Api.Data;
using Lectern.Api.Features.Articles;
using Lectern.Api.Features.Auth;
using Lectern.Api.Features.Fetching;
using Lectern.Api.Features.Health;
using Lectern.Api.Features.Tokens;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<ICurrentUser, HttpContextCurrentUser>();
builder.Services.AddLecternDatabase();
builder.Services.AddLecternAuth(builder.Configuration, builder.Environment);
builder.Services.AddLecternHealth();
builder.Services.AddScoped<ArticleSaver>();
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

app.Run();
