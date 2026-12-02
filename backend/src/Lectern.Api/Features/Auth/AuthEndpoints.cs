using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;

namespace Lectern.Api.Features.Auth;

public static class AuthEndpoints
{
    public sealed record RegisterRequest(string? UserName, string? Password);
    public sealed record LoginRequest(string? UserName, string? Password, bool RememberMe);
    public sealed record UserResponse(Guid Id, string UserName, bool IsAdmin);
    public sealed record AntiforgeryTokenResponse(string Token);

    /// <summary>What the sign-in page should offer. <see cref="Oidc"/> is null unless single sign-on is configured.</summary>
    public sealed record AuthOptionsResponse(bool RegistrationOpen, OidcProviderResponse? Oidc);
    public sealed record OidcProviderResponse(string DisplayName);

    // Checked against when the username doesn't exist, so response time doesn't reveal which usernames exist.
    private static readonly string DummyPasswordHash = new PasswordHasher<AppUser>().HashPassword(new AppUser(), "not-a-real-password");

    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth");
        group.MapGet("/antiforgery", GetAntiforgeryToken).AllowAnonymous();
        group.MapGet("/options", GetOptionsAsync).AllowAnonymous();
        group.MapPost("/register", RegisterAsync)
            .AllowAnonymous()
            .RequireRateLimiting(AuthSetup.AuthRateLimitPolicy)
            .ProducesProblem(StatusCodes.Status403Forbidden);
        group.MapPost("/login", LoginAsync)
            .AllowAnonymous()
            .RequireRateLimiting(AuthSetup.AuthRateLimitPolicy)
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        group.MapPost("/logout", LogoutAsync);
        group.MapGet("/me", MeAsync);
    }

    /// <summary>The token is tied to the signed-in user, so the client fetches a new one after login and logout.</summary>
    private static AntiforgeryTokenResponse GetAntiforgeryToken(HttpContext context, IAntiforgery antiforgery) =>
        new(antiforgery.GetAndStoreTokens(context).RequestToken!);

    private static async Task<AuthOptionsResponse> GetOptionsAsync(
        UserRegistration registration, IAuthenticationSchemeProvider schemes, CancellationToken cancellationToken) =>
        new(
            RegistrationOpen: await registration.IsOpenAsync(cancellationToken),
            Oidc: await schemes.GetSchemeAsync(OidcEndpoints.Scheme) is { } oidc ? new OidcProviderResponse(oidc.DisplayName ?? oidc.Name) : null);

    private static async Task<Results<Ok<UserResponse>, ValidationProblem, ProblemHttpResult>> RegisterAsync(
        RegisterRequest request,
        UserRegistration registration,
        UserManager<AppUser> users,
        SignInManager<AppUser> signIn,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.UserName) || string.IsNullOrEmpty(request.Password))
        {
            return ApiResults.Invalid("credentials", "Username and password are required.");
        }

        var password = request.Password;
        switch (await registration.RegisterAsync(request.UserName.Trim(), user => users.AddPasswordAsync(user, password), cancellationToken))
        {
            case RegistrationResult.Created created:
                await signIn.SignInAsync(created.User, isPersistent: false);
                return TypedResults.Ok(new UserResponse(created.User.Id, created.User.UserName!, created.IsAdmin));
            case RegistrationResult.Invalid invalid:
                return TypedResults.ValidationProblem(
                    invalid.Errors.GroupBy(e => e.Code).ToDictionary(g => g.Key, g => g.Select(e => e.Description).ToArray()));
            default:
                return TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden, title: "Registration is closed.");
        }
    }

    private static async Task<Results<Ok<UserResponse>, ProblemHttpResult>> LoginAsync(
        LoginRequest request, UserManager<AppUser> users, SignInManager<AppUser> signIn)
    {
        var password = request.Password ?? string.Empty;
        var user = string.IsNullOrWhiteSpace(request.UserName) ? null : await users.FindByNameAsync(request.UserName.Trim());

        // Single-sign-on accounts have no password. Answering like an unknown user keeps the timing the same and
        // stops password guesses from locking them out of single sign-on.
        if (user?.PasswordHash is null)
        {
            users.PasswordHasher.VerifyHashedPassword(new AppUser(), DummyPasswordHash, password);
            return InvalidLogin();
        }

        // Wrong passwords count towards lockout. Locked-out and wrong-password answers look the same.
        var result = await signIn.PasswordSignInAsync(user, password, request.RememberMe, lockoutOnFailure: true);
        if (!result.Succeeded)
        {
            return InvalidLogin();
        }

        return TypedResults.Ok(await ToResponseAsync(user, users));
    }

    private static async Task<NoContent> LogoutAsync(HttpContext context, SignInManager<AppUser> signIn)
    {
        await signIn.SignOutAsync();
        // Drop cached article bodies from the browser's HTTP cache on shared devices.
        context.Response.Headers["Clear-Site-Data"] = "\"cache\"";
        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<UserResponse>, UnauthorizedHttpResult>> MeAsync(HttpContext context, UserManager<AppUser> users)
    {
        if (await users.GetUserAsync(context.User) is not { } user)
        {
            return TypedResults.Unauthorized();
        }

        return TypedResults.Ok(await ToResponseAsync(user, users));
    }

    private static async Task<UserResponse> ToResponseAsync(AppUser user, UserManager<AppUser> users) =>
        new(user.Id, user.UserName!, await users.IsInRoleAsync(user, AuthSetup.AdminRole));

    private static ProblemHttpResult InvalidLogin() =>
        TypedResults.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Invalid username or password.");
}
