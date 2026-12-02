namespace Lectern.Api.Features.Imports;

public static class ImportSetup
{
    public static IServiceCollection AddImports(this IServiceCollection services)
    {
        services.AddSingleton<IImportParser, PocketImportParser>();
        services.AddSingleton<IImportParser, InstapaperImportParser>();
        services.AddSingleton<IImportParser, OmnivoreImportParser>();
        services.AddSingleton<IImportParser, UrlListImportParser>();
        services.AddSingleton<IImportParser, LecternImportParser>();
        services.AddSingleton<ImportWorkChannel>();
        services.AddScoped<ImportProcessor>();
        services.AddHostedService<ImportWorker>();
        return services;
    }
}
