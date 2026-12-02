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

if (await CliCommands.TryRunPreHostAsync(args) is { } preHostExitCode)
{
    return preHostExitCode;
}

var builder = WebApplication.CreateBuilder(args);

builder.AddLecternObservability();
builder.Services.AddLecternHosting(builder.Configuration);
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

if (await CliCommands.TryRunPostBuildAsync(args, app.Services) is { } commandExitCode)
{
    return commandExitCode;
}

await app.ApplyStartupMigrationsAsync();

app.UseForwardedHeaders();
app.UseSecurityHeaders();
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseLecternStaticFiles();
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
app.MapLecternSpaFallback();

await app.RunAsync();
return 0;
