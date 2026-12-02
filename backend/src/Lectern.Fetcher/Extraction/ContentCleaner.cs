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
            if (ImageSource(image, pageUrl) is { } source)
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

    /// <summary>The first candidate that is a usable absolute http(s) URL, or null.</summary>
    private static string? ImageSource(IElement image, Uri pageUrl) =>
        SourceCandidates(image).Select(candidate => PageUrls.Http(candidate, pageUrl)).FirstOrDefault(url => url is not null);

    /// <summary>In order of preference: lazy-loading attributes, a real src, then the widest srcset candidate.</summary>
    private static IEnumerable<string?> SourceCandidates(IElement image)
    {
        foreach (var attribute in LazySourceAttributes)
        {
            yield return image.GetAttribute(attribute);
        }

        yield return image.GetAttribute("src");

        foreach (var attribute in SrcsetAttributes)
        {
            yield return LargestCandidate(image.GetAttribute(attribute));
        }
    }

    /// <summary>"a.jpg 480w, b.jpg 1200w" → "b.jpg"; "a.jpg 1x, b.jpg 2x" → "b.jpg".</summary>
    private static string? LargestCandidate(string? srcset) =>
        srcset is null ? null : ParseSrcset(srcset).OrderByDescending(candidate => candidate.Size).Select(candidate => candidate.Url).FirstOrDefault();

    /// <summary>
    /// Follows the HTML srcset rules: a URL runs until whitespace, so commas inside it (common in CDN URLs such as
    /// "/fetch/w_424,c_limit/x.jpg") are kept; its descriptor runs until the next comma.
    /// </summary>
    private static IEnumerable<(string Url, double Size)> ParseSrcset(string srcset)
    {
        var position = 0;
        while (position < srcset.Length)
        {
            while (position < srcset.Length && (char.IsWhiteSpace(srcset[position]) || srcset[position] == ','))
            {
                position++;
            }

            var urlStart = position;
            while (position < srcset.Length && !char.IsWhiteSpace(srcset[position]))
            {
                position++;
            }

            var url = srcset[urlStart..position];
            string descriptor;
            if (url.EndsWith(','))
            {
                // "a.jpg, b.jpg 2x": a candidate without a descriptor.
                url = url.TrimEnd(',');
                descriptor = string.Empty;
            }
            else
            {
                var descriptorStart = position;
                while (position < srcset.Length && srcset[position] != ',')
                {
                    position++;
                }

                descriptor = srcset[descriptorStart..position].Trim();
            }

            if (url.Length > 0)
            {
                var size = double.TryParse(descriptor.TrimEnd('w', 'x'), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) ? parsed : 1;
                yield return (url, size);
            }
        }
    }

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
