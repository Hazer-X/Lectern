namespace Lectern.Fetcher.Extraction;

/// <summary>Resolves URLs found in a page against the page's own URL, keeping only safe schemes.</summary>
public static class PageUrls
{
    private const int MaxLength = 2048;

    /// <summary>An absolute http(s) URL, or null. For images, lead images and canonical links.</summary>
    public static string? Http(string? value, Uri pageUrl) => Resolve(value, pageUrl, allowMailto: false);

    /// <summary>An absolute http(s) or mailto URL, or null. For links in the article.</summary>
    public static string? Link(string? value, Uri pageUrl) => Resolve(value, pageUrl, allowMailto: true);

    private static string? Resolve(string? value, Uri pageUrl, bool allowMailto)
    {
        if (string.IsNullOrWhiteSpace(value) || !Uri.TryCreate(pageUrl, value.Trim(), out var url))
        {
            return null;
        }

        var allowed = url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps || (allowMailto && url.Scheme == Uri.UriSchemeMailto);
        return allowed && url.AbsoluteUri.Length <= MaxLength ? url.AbsoluteUri : null;
    }
}
