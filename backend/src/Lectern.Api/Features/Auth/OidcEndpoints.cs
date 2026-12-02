using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;

namespace Lectern.Api.Features.Auth;

/// <summary>
/// Optional single sign-on with any OpenID Connect provider. The scheme exists only when configured
/// (<see cref="OidcSettings.IsEnabled"/>); otherwise these endpoints answer 404.
/// </summary>
public static class OidcEndpoints
{
    public const string Scheme = "oidc";
    public const string CompletePath = "/api/auth/oidc/complete";

    public static void MapOidcEndpoints(this IEndpointRouteBuilder app)
    {
        // Full-page browser redirects, not calls the client makes with fetch: left out of the OpenAPI document.
        var group = app.MapGroup("/api/auth/oidc").AllowAnonymous().ExcludeFromDescription();
        group.MapGet("/login", LoginAsync);
        group.MapGet("/complete", CompleteAsync);
    }

    /// <summary>Starts the provider's sign-in (authorization code flow with PKCE).</summary>
    private static async Task<IResult> LoginAsync(
        IAuthenticationSchemeProvider schemes, SignInManager<AppUser> signIn, string? returnTo = null, bool rememberMe = false)
    {
        if (await schemes.GetSchemeAsync(Scheme) is null)
        {
            return Results.NotFound();
        }

        var redirectUrl = $"{CompletePath}?returnTo={Uri.EscapeDataString(ReturnUrl.Sanitize(returnTo))}{(rememberMe ? "&rememberMe=true" : "")}";
        return Results.Challenge(signIn.ConfigureExternalAuthenticationProperties(Scheme, redirectUrl), [Scheme]);
    }

    /// <summary>The provider's answer arrives here (via the external cookie): sign in, or create the account.</summary>
    private static async Task<IResult> CompleteAsync(
        HttpContext context,
        IAuthenticationSchemeProvider schemes,
        SignInManager<AppUser> signIn,
        UserManager<AppUser> users,
        UserRegistration registration,
        CancellationToken cancellationToken,
        string? returnTo = null,
        bool rememberMe = false)
    {
        if (await schemes.GetSchemeAsync(Scheme) is null)
        {
            return Results.NotFound();
        }

        var info = await signIn.GetExternalLoginInfoAsync();
        await context.SignOutAsync(IdentityConstants.ExternalScheme);
        if (info is null)
        {
            return LoginError("sso-failed");
        }

        var existing = await signIn.ExternalLoginSignInAsync(info.LoginProvider, info.ProviderKey, isPersistent: rememberMe, bypassTwoFactor: true);
        if (existing.Succeeded)
        {
            return Results.LocalRedirect(ReturnUrl.Sanitize(returnTo));
        }

        if (existing.IsLockedOut || existing.IsNotAllowed)
        {
            return LoginError("locked-out");
        }

        // A new provider identity always gets a new account. Linking it to an existing account by name or email
        // would let whoever controls that name at the provider take the account over.
        var userName = await UniqueUserNameAsync(info.Principal, users);
        switch (await registration.RegisterAsync(userName, user => users.AddLoginAsync(user, info), cancellationToken))
        {
            case RegistrationResult.Created created:
                await signIn.SignInAsync(created.User, isPersistent: rememberMe);
                return Results.LocalRedirect(ReturnUrl.Sanitize(returnTo));
            case RegistrationResult.Closed:
                return LoginError("registration-closed");
            default:
                return LoginError("sso-failed");
        }
    }

    private static async Task<string> UniqueUserNameAsync(ClaimsPrincipal principal, UserManager<AppUser> users)
    {
        var suggested = principal.FindFirstValue("preferred_username") ?? principal.FindFirstValue(ClaimTypes.Email) ?? string.Empty;
        var allowed = users.Options.User.AllowedUserNameCharacters;
        var cleaned = new string([.. suggested.Where(allowed.Contains).Take(40)]);
        var baseName = cleaned.Length > 0 ? cleaned : "user";

        var candidate = baseName;
        while (await users.FindByNameAsync(candidate) is not null)
        {
            candidate = $"{baseName}-{RandomNumberGenerator.GetHexString(6, lowercase: true)}";
        }

        return candidate;
    }

    /// <summary>The sign-in page, showing the message for <paramref name="code"/>.</summary>
    public static string LoginErrorPath(string code) => $"/login?error={code}";

    private static IResult LoginError(string code) => Results.LocalRedirect(LoginErrorPath(code));
}
