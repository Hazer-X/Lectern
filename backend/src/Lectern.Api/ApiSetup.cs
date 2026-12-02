using System.Text.Json.Serialization;

namespace Lectern.Api;

/// <summary>HTTP-wide behaviour of the Api: errors, JSON and the OpenAPI document.</summary>
public static class ApiSetup
{
    public static IServiceCollection AddLecternApi(this IServiceCollection services)
    {
        services.AddProblemDetails();

        // A request the framework can't bind (e.g. ?limit=abc) is the client's mistake: answer 400, not 500.
        services.Configure<ExceptionHandlerOptions>(options =>
            options.StatusCodeSelector = error => error is BadHttpRequestException badRequest
                ? badRequest.StatusCode
                : StatusCodes.Status500InternalServerError);

        services.ConfigureHttpJsonOptions(options =>
        {
            options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
            // The web defaults also accept numbers sent as strings, which makes every number "number | string" in the
            // OpenAPI document and the client's generated types.
            options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
        });

        // Servers would hold whichever host asked for the document; the committed copy must not depend on that.
        services.AddOpenApi(options => options.AddDocumentTransformer((document, _, _) =>
        {
            document.Servers = [];
            return Task.CompletedTask;
        }));
        return services;
    }

    /// <summary>/openapi/v1.json in Development only: the source of backend/openapi.json and the client's generated types.</summary>
    public static void MapLecternOpenApi(this WebApplication app)
    {
        if (app.Environment.IsDevelopment())
        {
            app.MapOpenApi().AllowAnonymous();
        }
    }
}
