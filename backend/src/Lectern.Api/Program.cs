using Lectern.Api;
using Lectern.Api.Data;
using Lectern.Api.Features.Articles;
using Lectern.Api.Features.Auth;
using Lectern.Api.Features.Export;
using Lectern.Api.Features.Fetching;
using Lectern.Api.Features.Health;
using Lectern.Api.Features.Highlights;
using Lectern.Api.Features.Imports;
using Lectern.Api.Features.Settings;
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
builder.Services.AddImports();
builder.Services.AddReaderSettings();

var app = builder.Build();

app.UseSecurityHeaders();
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
app.MapHighlightEndpoints();
app.MapImportEndpoints();
app.MapExportEndpoints();
app.MapSettingsEndpoints();

app.Run();
