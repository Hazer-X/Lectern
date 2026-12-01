using System.Security.Claims;

namespace Lectern.Api.Features.Auth;

/// <summary>The user whose data the current unit of work may see. Null means nobody: user-owned queries return nothing.</summary>
public interface ICurrentUser
{
    Guid? UserId { get; }
}

public static class CurrentUserExtensions
{
    /// <summary>The user id on endpoints that require sign-in; throws if called without one (a programming error).</summary>
    public static Guid RequireUserId(this ICurrentUser currentUser) =>
        currentUser.UserId ?? throw new InvalidOperationException("This operation requires a signed-in user.");
}

/// <summary>The signed-in user of the current HTTP request.</summary>
public sealed class HttpContextCurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    public Guid? UserId =>
        Guid.TryParse(httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
}

/// <summary>A fixed user, for background work done on one user's behalf and for tests.</summary>
public sealed class FixedCurrentUser(Guid? userId) : ICurrentUser
{
    public Guid? UserId => userId;
}
