using System.Security.Claims;
using Lectern.Api.Features.Tokens;
using Microsoft.AspNetCore.Antiforgery;

namespace Lectern.Api.Features.Auth;

/// <summary>
/// Requires a valid anti-forgery token (header <see cref="HeaderName"/>) on every state-changing request.
/// Minimal APIs only check form posts by themselves; this covers JSON too.
/// The one exception is a request authenticated only by a personal API token: browsers never attach those on their
/// own, so such a request can't be forged by another site. A cookie on the same request still needs the token.
/// Runs after authorization, which is where the API-token scheme signs the request in.
/// </summary>
public sealed class AntiforgeryValidationMiddleware(RequestDelegate next, IAntiforgery antiforgery)
{
    public const string HeaderName = "X-XSRF-TOKEN";

    /// <summary>ProblemDetails type of the rejection; the client fetches a fresh token and retries once when it sees it.</summary>
    public const string ProblemType = "urn:lectern:problem:antiforgery";

    public async Task InvokeAsync(HttpContext context)
    {
        if (RequiresValidation(context) && !await antiforgery.IsRequestValidAsync(context))
        {
            await Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Missing or invalid anti-forgery token.", type: ProblemType)
                .ExecuteAsync(context);
            return;
        }

        await next(context);
    }

    private static bool RequiresValidation(HttpContext context)
    {
        var method = context.Request.Method;
        var isSafe = HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method) || HttpMethods.IsTrace(method);
        return !isSafe && !IsApiTokenOnly(context.User);
    }

    private static bool IsApiTokenOnly(ClaimsPrincipal user)
    {
        var signedIn = user.Identities.Where(identity => identity.IsAuthenticated).ToList();
        return signedIn.Count > 0 && signedIn.All(identity => identity.AuthenticationType == ApiTokenAuthenticationHandler.SchemeName);
    }
}
