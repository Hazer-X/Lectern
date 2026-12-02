using System.Security.Claims;
using System.Text.Encodings.Web;
using Lectern.Api.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Lectern.Api.Features.Tokens;

/// <summary>
/// Authenticates "Authorization: Bearer lec_..." personal API tokens. Runs only on endpoints whose policy names this
/// scheme (<see cref="Auth.AuthSetup.SaveApiPolicy"/>); everywhere else the cookie is the only way in.
/// </summary>
public sealed class ApiTokenAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    LecternDbContext db,
    TimeProvider clock)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "ApiToken";
    private const string BearerPrefix = "Bearer ";

    /// <summary>LastUsedAt is informational, so a burst of saves writes it once rather than on every request.</summary>
    private static readonly TimeSpan LastUsedPrecision = TimeSpan.FromMinutes(1);

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header = Request.Headers.Authorization.ToString();
        if (!header.StartsWith(BearerPrefix, StringComparison.Ordinal))
        {
            return AuthenticateResult.NoResult();
        }

        var hash = ApiTokenSecret.Hash(header[BearerPrefix.Length..].Trim());

        // Nobody is signed in yet, so this lookup by hash is the one place that bypasses the per-user filter.
        var tokens = db.ApiTokens.IgnoreQueryFilters([LecternDbContext.UserIsolationFilter]).Where(t => t.TokenHash == hash);
        var token = await tokens.Select(t => new { t.UserId }).SingleOrDefaultAsync(Context.RequestAborted);
        if (token is null)
        {
            return AuthenticateResult.Fail("Invalid API token.");
        }

        var now = clock.GetUtcNow();
        var staleBefore = now - LastUsedPrecision;
        await tokens
            .Where(t => t.LastUsedAt == null || t.LastUsedAt < staleBefore)
            .ExecuteUpdateAsync(t => t.SetProperty(x => x.LastUsedAt, now), Context.RequestAborted);

        var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, token.UserId.ToString())], SchemeName);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName));
    }
}
