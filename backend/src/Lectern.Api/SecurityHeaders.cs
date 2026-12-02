namespace Lectern.Api;

/// <summary>Browser protections sent with every response. The policy is written for the SPA; JSON answers ignore it.</summary>
public static class SecurityHeaders
{
    /// <summary>
    /// Scripts, styles and API calls from this origin only. Article images come from anywhere over https (http ones
    /// are upgraded by the reader), never plugins, and no other site may frame the app.
    /// </summary>
    public const string ContentSecurityPolicy =
        "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' https: data:; connect-src 'self'; " +
        "font-src 'self'; object-src 'none'; base-uri 'none'; form-action 'self'; frame-ancestors 'none'";

    public static WebApplication UseSecurityHeaders(this WebApplication app)
    {
        app.Use((context, next) =>
        {
            // Added as the response starts: the exception handler clears headers set before it ran.
            context.Response.OnStarting(
                static state =>
                {
                    var headers = ((HttpResponse)state).Headers;
                    headers.ContentSecurityPolicy = ContentSecurityPolicy;
                    headers.XContentTypeOptions = "nosniff";
                    headers.XFrameOptions = "DENY";
                    headers["Referrer-Policy"] = "no-referrer";
                    headers["Cross-Origin-Opener-Policy"] = "same-origin";
                    return Task.CompletedTask;
                },
                context.Response);
            return next(context);
        });
        return app;
    }
}
