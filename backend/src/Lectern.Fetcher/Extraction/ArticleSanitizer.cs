using Ganss.Xss;

namespace Lectern.Fetcher.Extraction;

/// <summary>
/// The XSS boundary: only basic text, list, table, link and image markup survives, with href/src/alt/title only and
/// http/https/mailto URLs. Unknown tags are unwrapped (their text is kept); active content is dropped with its contents.
/// </summary>
public static class ArticleSanitizer
{
    public static readonly IReadOnlySet<string> AllowedTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "p", "br", "hr", "h1", "h2", "h3", "h4", "h5", "h6", "a", "img", "figure", "figcaption", "blockquote", "pre", "code",
        "ul", "ol", "li", "em", "strong", "b", "i", "u", "s", "sub", "sup",
        "table", "caption", "thead", "tbody", "tfoot", "tr", "th", "td",
    };

    public static readonly IReadOnlySet<string> AllowedAttributes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "href", "src", "alt", "title",
    };

    public static readonly IReadOnlySet<string> AllowedSchemes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "http", "https", "mailto",
    };

    /// <summary>Removed together with everything inside them, instead of being unwrapped.</summary>
    public static readonly IReadOnlySet<string> DroppedWithContent = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "script", "style", "noscript", "template", "iframe", "frame", "frameset", "object", "embed", "applet",
        "svg", "math", "form", "input", "button", "select", "textarea", "option", "link", "meta", "base",
        "canvas", "audio", "video", "source", "track", "head", "title",
    };

    private static readonly HtmlSanitizer Sanitizer = Create();

    public static string Sanitize(string html, Uri pageUrl) => Sanitizer.Sanitize(html, pageUrl.AbsoluteUri);

    private static HtmlSanitizer Create()
    {
        var sanitizer = new HtmlSanitizer { KeepChildNodes = true, AllowDataAttributes = false };
        Replace(sanitizer.AllowedTags, AllowedTags);
        Replace(sanitizer.AllowedAttributes, AllowedAttributes);
        Replace(sanitizer.AllowedSchemes, AllowedSchemes);
        Replace(sanitizer.UriAttributes, ["href", "src"]);
        sanitizer.UriListAttributes.Clear();
        sanitizer.AllowedCssProperties.Clear();
        sanitizer.AllowedAtRules.Clear();
        sanitizer.AllowedClasses.Clear();
        sanitizer.RemovingTag += (_, e) =>
        {
            if (DroppedWithContent.Contains(e.Tag.LocalName))
            {
                e.Cancel = true;
                e.Tag.Remove();
            }
        };
        return sanitizer;
    }

    private static void Replace(ISet<string> target, IEnumerable<string> values)
    {
        target.Clear();
        target.UnionWith(values);
    }
}
