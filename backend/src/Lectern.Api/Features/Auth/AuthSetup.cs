using System.Globalization;
using System.Threading.RateLimiting;
using Lectern.Api.Data;
using Lectern.Api.Features.Tokens;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace Lectern.Api.Features.Auth;

/// <summary>Settings from the "Auth" configuration section (environment variables: Auth__RegistrationEnabled, ...).</summary>
public sealed class AuthOptions
{
    /// <summary>Whether people can register after the first user (who always can, and becomes admin).</summary>
    public bool RegistrationEnabled { get; set; }

    /// <summary>Login and registration attempts allowed per client IP per minute.</summary>
    public int AttemptsPerMinute { get; set; } = 10;

    /// <summary>
    /// Allow session and anti-forgery cookies over plain HTTP (for local evaluation without TLS).
    /// Leave false behind a TLS reverse proxy or Tailscale.
    /// </summary>
    public bool AllowInsecureHttp { get; set; }
}

/// <summary>Optional OpenID Connect provider ("Auth:Oidc" section; environment variables Auth__Oidc__Authority, ...).</summary>
public sealed class OidcSettings
{
    public string? Authority { get; set; }
    public string? ClientId { get; set; }
    public string? ClientSecret { get; set; }

    /// <summary>Shown on the sign-in button.</summary>
    public string DisplayName { get; set; } = "Single sign-on";

    public bool IsEnabled => !string.IsNullOrWhiteSpace(Authority) && !string.IsNullOrWhiteSpace(ClientId);
}

public static class AuthSetup
{
    public const string AdminRole = "Admin";
    public const string AuthRateLimitPolicy = "auth";

    /// <summary>The only policy that accepts personal API tokens (besides the cookie). Used by the save endpoint alone.</summary>
    public const string SaveApiPolicy = "SaveApi";

    public static IServiceCollection AddLecternAuth(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        services.Configure<AuthOptions>(configuration.GetSection("Auth"));

        services.AddIdentityCore<AppUser>(options =>
            {
                // Length over composition rules (NIST SP 800-63B).
                options.Password.RequiredLength = 10;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                options.Lockout.AllowedForNewUsers = true;
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<LecternDbContext>()
            .AddSignInManager()
            .AddDefaultTokenProviders();

        var authentication = services.AddAuthentication(IdentityConstants.ApplicationScheme);
        authentication.AddIdentityCookies();
        authentication.AddScheme<AuthenticationSchemeOptions, ApiTokenAuthenticationHandler>(
            ApiTokenAuthenticationHandler.SchemeName, configureOptions: null);

        var oidc = configuration.GetSection("Auth:Oidc").Get<OidcSettings>() ?? new OidcSettings();
        if (oidc.IsEnabled)
        {
            authentication.AddOpenIdConnect(OidcEndpoints.Scheme, oidc.DisplayName, options =>
            {
                // The provider's answer lands in Identity's short-lived external cookie; OidcEndpoints takes it from there.
                options.SignInScheme = IdentityConstants.ExternalScheme;
                options.Authority = oidc.Authority;
                options.ClientId = oidc.ClientId;
                options.ClientSecret = oidc.ClientSecret;
                options.ResponseType = OpenIdConnectResponseType.Code;
                options.UsePkce = true;
                options.Scope.Add("email");
                options.GetClaimsFromUserInfoEndpoint = true;
                options.SaveTokens = false;
                // A cancelled sign-in, an expired correlation cookie or a bad provider answer would otherwise be a 500.
                options.Events.OnRemoteFailure = context =>
                {
                    context.Response.Redirect(OidcEndpoints.LoginErrorPath("sso-failed"));
                    context.HandleResponse();
                    return Task.CompletedTask;
                };
            });
        }

        services.AddScoped<UserRegistration>();

        var authOptions = configuration.GetSection("Auth").Get<AuthOptions>() ?? new AuthOptions();

        services.ConfigureApplicationCookie(options =>
        {
            options.Cookie.Name = "lectern.auth";
            options.Cookie.HttpOnly = true;
            options.Cookie.SecurePolicy = authOptions.AllowInsecureHttp ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.ExpireTimeSpan = TimeSpan.FromDays(14);
            options.SlidingExpiration = true;
            // An API answers with status codes, not redirects to a login page.
            options.Events.OnRedirectToLogin = context => SetStatus(context, StatusCodes.Status401Unauthorized);
            options.Events.OnRedirectToAccessDenied = context => SetStatus(context, StatusCodes.Status403Forbidden);
        });

        services.AddAuthorizationBuilder()
            // Secure by default: every endpoint needs a signed-in (cookie) user unless it says AllowAnonymous.
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
            .AddPolicy(SaveApiPolicy, policy => policy
                .AddAuthenticationSchemes(IdentityConstants.ApplicationScheme, ApiTokenAuthenticationHandler.SchemeName)
                .RequireAuthenticatedUser());

        services.AddAntiforgery(options =>
        {
            options.HeaderName = AntiforgeryValidationMiddleware.HeaderName;
            options.Cookie.Name = "lectern.af";
            // With Always, ASP.NET Core refuses anti-forgery on any non-HTTPS request. Development runs on
            // http://localhost behind the Vite proxy; production must see HTTPS (directly or via forwarded headers).
            options.Cookie.SecurePolicy = environment.IsDevelopment() || authOptions.AllowInsecureHttp
                ? CookieSecurePolicy.SameAsRequest
                : CookieSecurePolicy.Always;
            options.Cookie.SameSite = SameSiteMode.Strict;
        });

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = (context, _) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    context.HttpContext.Response.Headers.RetryAfter =
                        ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
                }

                return ValueTask.CompletedTask;
            };
            options.AddPolicy(AuthRateLimitPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = context.RequestServices.GetRequiredService<IOptions<AuthOptions>>().Value.AttemptsPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                }));
        });

        return services;
    }

    public static WebApplication UseLecternAuth(this WebApplication app)
    {
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseRateLimiter();
        app.UseMiddleware<AntiforgeryValidationMiddleware>();
        return app;
    }

    private static Task SetStatus(RedirectContext<CookieAuthenticationOptions> context, int statusCode)
    {
        context.Response.StatusCode = statusCode;
        return Task.CompletedTask;
    }
}
