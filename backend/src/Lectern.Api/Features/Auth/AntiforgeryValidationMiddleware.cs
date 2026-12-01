using Microsoft.AspNetCore.Antiforgery;

namespace Lectern.Api.Features.Auth;

/// <summary>
/// Requires a valid anti-forgery token (header <see cref="HeaderName"/>) on every state-changing request.
/// Minimal APIs only check form posts by themselves; this covers JSON too. An endpoint opts out only with
/// <c>.DisableAntiforgery()</c>, which is reserved for the API-token save endpoint (tokens aren't sent by browsers
/// automatically, so they can't be forged cross-site).
/// </summary>
public sealed class AntiforgeryValidationMiddleware(RequestDelegate next, IAntiforgery antiforgery)
{
    public const string HeaderName = "X-XSRF-TOKEN";

    public async Task InvokeAsync(HttpContext context)
    {
        if (RequiresValidation(context) && !await antiforgery.IsRequestValidAsync(context))
        {
            await Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Missing or invalid anti-forgery token.")
                .ExecuteAsync(context);
            return;
        }

        await next(context);
    }

    private static bool RequiresValidation(HttpContext context)
    {
        var method = context.Request.Method;
        var isSafe = HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method) || HttpMethods.IsTrace(method);
        return !isSafe && context.GetEndpoint()?.Metadata.GetMetadata<IAntiforgeryMetadata>() is not { RequiresValidation: false };
    }
}
