namespace Lectern.Api.Features.Auth;

/// <summary>Where to send someone after sign-in: only paths on this site (no //host or /\host tricks).</summary>
public static class ReturnUrl
{
    public static string Sanitize(string? value) =>
        value is not null && value.StartsWith('/') && !value.StartsWith("//", StringComparison.Ordinal) && !value.StartsWith("/\\", StringComparison.Ordinal)
            ? value
            : "/";
}
