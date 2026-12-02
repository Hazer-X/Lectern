using Microsoft.AspNetCore.Http.HttpResults;
using static Lectern.Api.ApiResults;

namespace Lectern.Api.Features.Settings;

public static class SettingsEndpoints
{
    /// <summary>Every field is required: a save replaces all the settings.</summary>
    public sealed record SaveSettingsRequest(ReaderTheme? Theme, ReaderFont? FontFamily, int? FontSize, int? LineWidth);

    public static IServiceCollection AddReaderSettings(this IServiceCollection services)
    {
        services.AddMemoryCache();
        services.AddScoped<UserSettingsStore>();
        return services;
    }

    public static void MapSettingsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/settings");
        group.MapGet("/", GetAsync);
        group.MapPut("/", SaveAsync);
    }

    private static async Task<Ok<ReaderSettings>> GetAsync(UserSettingsStore store, CancellationToken cancellationToken) =>
        TypedResults.Ok(await store.GetAsync(cancellationToken));

    private static async Task<Results<Ok<ReaderSettings>, ValidationProblem>> SaveAsync(
        SaveSettingsRequest request, UserSettingsStore store, CancellationToken cancellationToken)
    {
        // Enums also bind from numbers, so an undefined value like 7 has to be refused here.
        if (request.Theme is not { } theme || !Enum.IsDefined(theme))
        {
            return Invalid("theme", "Choose system, light, dark or sepia.");
        }

        if (request.FontFamily is not { } fontFamily || !Enum.IsDefined(fontFamily))
        {
            return Invalid("fontFamily", "Choose serif, sans or mono.");
        }

        if (request.FontSize is not { } fontSize || fontSize is < ReaderLimits.MinFontSize or > ReaderLimits.MaxFontSize)
        {
            return Invalid("fontSize", $"Choose a text size from {ReaderLimits.MinFontSize} to {ReaderLimits.MaxFontSize}.");
        }

        if (request.LineWidth is not { } lineWidth || lineWidth is < ReaderLimits.MinLineWidth or > ReaderLimits.MaxLineWidth)
        {
            return Invalid("lineWidth", $"Choose a line width from {ReaderLimits.MinLineWidth} to {ReaderLimits.MaxLineWidth}.");
        }

        var settings = new ReaderSettings(theme, fontFamily, fontSize, lineWidth);
        await store.SaveAsync(settings, cancellationToken);
        return TypedResults.Ok(settings);
    }
}
