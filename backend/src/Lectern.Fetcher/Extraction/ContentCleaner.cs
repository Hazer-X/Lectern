using System.Globalization;
using AngleSharp.Dom;

namespace Lectern.Fetcher.Extraction;

/// <summary>
/// Tidies extracted article HTML before sanitizing: real image sources for lazy-loaded images, absolute URLs,
/// no empty elements. Runs before <see cref="ArticleSanitizer"/>, which would strip the data-* attributes it needs.
/// </summary>
public static class ContentCleaner
{
    private static readonly string[] LazySourceAttributes = ["data-src", "data-original", "data-lazy-src", "data-url", "data-hi-res-src"];
    private static readonly string[] SrcsetAttributes = ["srcset", "data-srcset"];
    private static readonly HashSet<string> KeptWhenEmpty = new(StringComparer.OrdinalIgnoreCase) { "img", "br", "hr", "td", "th" };

    public static string Clean(string html, Uri pageUrl)
    {
        using var document = HtmlFragment.Parse(html);
        var body = document.Body!;

        foreach (var element in body.QuerySelectorAll("*").Where(e => ArticleSanitizer.DroppedWithContent.Contains(e.LocalName)).ToArray())
        {
            element.Remove();
        }

        foreach (var image in body.QuerySelectorAll("img").ToArray())
        {
            if (PageUrls.Http(ImageSource(image), pageUrl) is { } source)
            {
                image.SetAttribute("src", source);
            }
            else
            {
                image.Remove();
            }
        }

        foreach (var link in body.QuerySelectorAll("a[href]"))
        {
            if (PageUrls.Link(link.GetAttribute("href"), pageUrl) is { } href)
            {
                link.SetAttribute("href", href);
            }
            else
            {
                link.RemoveAttribute("href");
            }
        }

        RemoveEmptyElements(body);
        return body.InnerHtml;
    }

    /// <summary>Lazy-loading attribute, then a real src, then the widest srcset candidate.</summary>
    private static string? ImageSource(IElement image)
    {
        var lazy = LazySourceAttributes.Select(image.GetAttribute).FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
        if (lazy is not null)
        {
            return lazy;
        }

        var src = image.GetAttribute("src");
        if (!string.IsNullOrWhiteSpace(src) && !src.TrimStart().StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            return src;
        }

        return SrcsetAttributes.Select(image.GetAttribute).Select(LargestCandidate).FirstOrDefault(value => value is not null);
    }

    /// <summary>"a.jpg 480w, b.jpg 1200w" → "b.jpg"; "a.jpg 1x, b.jpg 2x" → "b.jpg".</summary>
    private static string? LargestCandidate(string? srcset) =>
        srcset?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(candidate => candidate.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Where(parts => parts.Length > 0)
            .MaxBy(parts => parts.Length > 1 && double.TryParse(parts[1].TrimEnd('w', 'x'), NumberStyles.Float, CultureInfo.InvariantCulture, out var size) ? size : 1)?[0];

    /// <summary>Innermost first, so a wrapper that only held empty elements goes too.</summary>
    private static void RemoveEmptyElements(IElement root)
    {
        foreach (var element in root.QuerySelectorAll("*").Reverse().ToArray())
        {
            var isEmpty = !KeptWhenEmpty.Contains(element.LocalName)
                && string.IsNullOrWhiteSpace(element.TextContent)
                && element.QuerySelector("img, br, hr") is null;
            if (isEmpty)
            {
                element.Remove();
            }
        }
    }
}
