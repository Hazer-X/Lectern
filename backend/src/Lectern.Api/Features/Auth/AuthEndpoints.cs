using Lectern.Api.Data;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Lectern.Api.Features.Auth;

public static class AuthEndpoints
{
    public sealed record RegisterRequest(string? UserName, string? Password);
    public sealed record LoginRequest(string? UserName, string? Password, bool RememberMe);
    public sealed record UserResponse(Guid Id, string UserName, bool IsAdmin);
    public sealed record AntiforgeryTokenResponse(string Token);

    /// <summary>What the sign-in page should offer. Registration is open for the first user, or when enabled.</summary>
    public sealed record AuthOptionsResponse(bool RegistrationOpen);

    // One registration at a time, so two simultaneous first sign-ups can't both become admin
    // (Lectern runs as a single Api instance).
    private static readonly SemaphoreSlim RegistrationLock = new(1, 1);

    // Checked against when the username doesn't exist, so response time doesn't reveal which usernames exist.
    private static readonly string DummyPasswordHash = new PasswordHasher<AppUser>().HashPassword(new AppUser(), "not-a-real-password");

    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth");
        group.MapGet("/antiforgery", GetAntiforgeryToken).AllowAnonymous();
        group.MapGet("/options", GetOptionsAsync).AllowAnonymous();
        group.MapPost("/register", RegisterAsync).AllowAnonymous().RequireRateLimiting(AuthSetup.AuthRateLimitPolicy);
        group.MapPost("/login", LoginAsync).AllowAnonymous().RequireRateLimiting(AuthSetup.AuthRateLimitPolicy);
        group.MapPost("/logout", LogoutAsync);
        group.MapGet("/me", MeAsync);
    }

    /// <summary>The token is tied to the signed-in user, so the client fetches a new one after login and logout.</summary>
    private static AntiforgeryTokenResponse GetAntiforgeryToken(HttpContext context, IAntiforgery antiforgery) =>
        new(antiforgery.GetAndStoreTokens(context).RequestToken!);

    private static async Task<AuthOptionsResponse> GetOptionsAsync(
        UserManager<AppUser> users, IOptions<AuthOptions> options, CancellationToken cancellationToken) =>
        new(RegistrationOpen: options.Value.RegistrationEnabled || !await users.Users.AnyAsync(cancellationToken));

    private static async Task<IResult> RegisterAsync(
        RegisterRequest request,
        LecternDbContext db,
        UserManager<AppUser> users,
        RoleManager<IdentityRole<Guid>> roles,
        SignInManager<AppUser> signIn,
        IOptions<AuthOptions> options,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.UserName) || string.IsNullOrEmpty(request.Password))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["credentials"] = ["Username and password are required."] });
        }

        await RegistrationLock.WaitAsync(cancellationToken);
        try
        {
            var isFirstUser = !await users.Users.AnyAsync(cancellationToken);
            if (!isFirstUser && !options.Value.RegistrationEnabled)
            {
                return Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: "Registration is closed.");
            }

            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var user = new AppUser { UserName = request.UserName.Trim() };
            var created = await users.CreateAsync(user, request.Password);
            if (!created.Succeeded)
            {
                return Results.ValidationProblem(created.Errors.GroupBy(e => e.Code).ToDictionary(g => g.Key, g => g.Select(e => e.Description).ToArray()));
            }

            if (isFirstUser)
            {
                if (!await roles.RoleExistsAsync(AuthSetup.AdminRole))
                {
                    await roles.CreateAsync(new IdentityRole<Guid>(AuthSetup.AdminRole));
                }

                await users.AddToRoleAsync(user, AuthSetup.AdminRole);
            }

            await transaction.CommitAsync(cancellationToken);
            await signIn.SignInAsync(user, isPersistent: false);
            return Results.Ok(new UserResponse(user.Id, user.UserName, IsAdmin: isFirstUser));
        }
        finally
        {
            RegistrationLock.Release();
        }
    }

    private static async Task<IResult> LoginAsync(LoginRequest request, UserManager<AppUser> users, SignInManager<AppUser> signIn)
    {
        var password = request.Password ?? string.Empty;
        var user = string.IsNullOrWhiteSpace(request.UserName) ? null : await users.FindByNameAsync(request.UserName.Trim());
        if (user is null)
        {
            users.PasswordHasher.VerifyHashedPassword(new AppUser(), DummyPasswordHash, password);
            return InvalidLogin();
        }

        // Wrong passwords count towards lockout. Locked-out and wrong-password answers look the same.
        var result = await signIn.PasswordSignInAsync(user, password, request.RememberMe, lockoutOnFailure: true);
        return result.Succeeded ? Results.Ok(await ToResponseAsync(user, users)) : InvalidLogin();
    }

    private static async Task<IResult> LogoutAsync(SignInManager<AppUser> signIn)
    {
        await signIn.SignOutAsync();
        return Results.NoContent();
    }

    private static async Task<IResult> MeAsync(HttpContext context, UserManager<AppUser> users) =>
        await users.GetUserAsync(context.User) is { } user ? Results.Ok(await ToResponseAsync(user, users)) : Results.Unauthorized();

    private static async Task<UserResponse> ToResponseAsync(AppUser user, UserManager<AppUser> users) =>
        new(user.Id, user.UserName!, await users.IsInRoleAsync(user, AuthSetup.AdminRole));

    private static IResult InvalidLogin() =>
        Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Invalid username or password.");
}
