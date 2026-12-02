using Lectern.Api;
using Lectern.Api.Data;
using Lectern.Api.Features.Articles;
using Lectern.Api.Features.Auth;
using Lectern.Api.Features.Fetching;
using Lectern.Api.Features.Health;
using Lectern.Api.Features.Tags;
using Lectern.Api.Features.Tokens;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddLecternApi();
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
app.MapLecternOpenApi();
app.MapAuthEndpoints();
app.MapOidcEndpoints();
app.MapTokenEndpoints();
app.MapArticleEndpoints();
app.MapTagEndpoints();

app.Run();
