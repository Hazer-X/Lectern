using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Lectern.Api.Features.Articles;

/// <summary>
/// Turns a pasted link into the canonical form used to detect duplicates: http(s) only, lowercase host, no fragment,
/// no default port and no tracking parameters. Path and the remaining query keep their case and order.
/// </summary>
public static partial class UrlNormalizer
{
    public const int MaxLength = 2048;

    private static readonly HashSet<string> TrackingParameters = new(StringComparer.OrdinalIgnoreCase)
    {
        "fbclid", "gclid", "dclid", "msclkid", "yclid", "igshid", "mc_cid", "mc_eid", "_hsenc", "_hsmi",
    };

    /// <summary>The normalized URL, or null if the input isn't a usable http(s) link.</summary>
    public static Uri? Normalize(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return null;
        }

        // "example.com/post" (no scheme) is common when pasting; anything starting with a scheme is taken as written.
        // Only a leading scheme counts: "example.com/share?u=https://other.example" has none.
        var text = input.Trim();
        if (!Uri.TryCreate(LeadingScheme().IsMatch(text) ? text : $"https://{text}", UriKind.Absolute, out var url))
        {
            return null;
        }

        if (url.Scheme != Uri.UriSchemeHttp && url.Scheme != Uri.UriSchemeHttps)
        {
            return null;
        }

        // Links with user:password@ carry credentials; they aren't saved.
        if (url.UserInfo.Length > 0 || url.Host.Length == 0)
        {
            return null;
        }

        var normalized = new UriBuilder(url)
        {
            Host = url.IdnHost,
            Port = url.IsDefaultPort ? -1 : url.Port,
            Fragment = string.Empty,
            Query = WithoutTracking(url.Query),
        }.Uri;
        return normalized.AbsoluteUri.Length <= MaxLength ? normalized : null;
    }

    /// <summary>SHA-256 of the normalized URL: the per-user duplicate key.</summary>
    public static byte[] Hash(Uri normalizedUrl) => SHA256.HashData(Encoding.UTF8.GetBytes(normalizedUrl.AbsoluteUri));

    private static string WithoutTracking(string query)
    {
        var kept = query.TrimStart('?')
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Where(parameter =>
            {
                var name = Uri.UnescapeDataString(parameter.Split('=', 2)[0]);
                return !name.StartsWith("utm_", StringComparison.OrdinalIgnoreCase) && !TrackingParameters.Contains(name);
            });
        return string.Join('&', kept);
    }

    [GeneratedRegex("^[a-zA-Z][a-zA-Z0-9+.-]*://")]
    private static partial Regex LeadingScheme();
}
