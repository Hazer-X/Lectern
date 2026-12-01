using AngleSharp.Dom;
using Lectern.Fetcher.Extraction;

namespace Lectern.Fetcher.Tests.Extraction;

public sealed class ArticleSanitizerTests
{
    private static readonly Uri PageUrl = new("https://site.example/posts/1");

    public static TheoryData<string> XssPayloads =>
    [
        "<script>alert(1)</script>",
        "<p>ok</p><script src=\"https://evil.example/x.js\"></script>",
        "<img src=x onerror=alert(1)>",
        "<img src=\"https://ok.example/a.png\" onerror=\"alert(1)\">",
        "<a href=\"javascript:alert(1)\">x</a>",
        "<a href=\"JaVaScRiPt:alert(1)\">x</a>",
        "<a href=\"java&#x09;script:alert(1)\">x</a>",
        "<a href=\" javascript:alert(1)\">x</a>",
        "<a href=\"vbscript:msgbox(1)\">x</a>",
        "<a href=\"data:text/html;base64,PHNjcmlwdD5hbGVydCgxKTwvc2NyaXB0Pg==\">x</a>",
        "<img src=\"data:image/svg+xml;base64,PHN2ZyBvbmxvYWQ9YWxlcnQoMSk+\">",
        "<svg onload=alert(1)>",
        "<svg><script>alert(1)</script></svg>",
        "<math><mtext><table><mglyph><style><img src=x onerror=alert(1)>",
        "<noscript><p title=\"</noscript><img src=x onerror=alert(1)>\"></noscript>",
        "<iframe src=\"https://evil.example\"></iframe>",
        "<iframe srcdoc=\"<script>alert(1)</script>\"></iframe>",
        "<object data=\"https://evil.example/x.swf\"></object>",
        "<embed src=\"https://evil.example/x.swf\">",
        "<form action=\"https://evil.example\"><input name=\"q\"><button>Go</button></form>",
        "<style>body{display:none}</style>",
        "<p style=\"background:url(javascript:alert(1))\">x</p>",
        "<base href=\"javascript:alert(1)//\">",
        "<meta http-equiv=\"refresh\" content=\"0;url=javascript:alert(1)\">",
        "<link rel=\"stylesheet\" href=\"https://evil.example/x.css\">",
        "<details open ontoggle=alert(1)>x</details>",
        "<p onclick=\"alert(1)\">x</p>",
        "<a href=\"https://ok.example\" target=\"_blank\" onmouseover=\"alert(1)\">x</a>",
        "<img src=\"https://ok.example/a.png\" srcset=\"javascript:alert(1)\">",
        "<table background=\"javascript:alert(1)\"><tr><td>x</td></tr></table>",
        "<div data-bind=\"click: alert(1)\" class=\"x\" id=\"y\">x</div>",
        "<!--<img src=x onerror=alert(1)>-->",
        "<template><img src=x onerror=alert(1)></template>",
        "<video src=\"https://evil.example/x.mp4\" onerror=\"alert(1)\"></video>",
        "<a href=\"//evil.example\">protocol-relative is fine once absolute</a>",
    ];

    [Theory]
    [MemberData(nameof(XssPayloads))]
    public void Output_ContainsOnlyAllowedMarkup(string payload)
    {
        AssertOnlyAllowedMarkup(ArticleSanitizer.Sanitize(payload, PageUrl));
    }

    [Fact]
    public void SafeMarkup_IsKept()
    {
        const string html = "<p>Hello <strong>world</strong>, see <a href=\"https://ok.example/x\" title=\"More\">this</a>.</p>"
            + "<ul><li>One</li></ul><figure><img src=\"https://ok.example/a.png\" alt=\"A\"><figcaption>Cap</figcaption></figure>";

        Assert.Equal(html, ArticleSanitizer.Sanitize(html, PageUrl));
    }

    [Fact]
    public void UnknownTags_AreUnwrapped_KeepingTheirText()
    {
        var output = ArticleSanitizer.Sanitize("<div class=\"wrap\"><section><p>Kept <span>text</span></p></section></div>", PageUrl);

        Assert.Equal("<p>Kept text</p>", output);
    }

    [Theory]
    [InlineData("<script>secretScript()</script>", "secretScript")]
    [InlineData("<style>.secret-style{}</style>", "secret-style")]
    [InlineData("<svg><text>secret-svg</text></svg>", "secret-svg")]
    [InlineData("<form><label>secret-form</label></form>", "secret-form")]
    public void ActiveContent_IsDroppedWithItsContents(string payload, string marker)
    {
        Assert.DoesNotContain(marker, ArticleSanitizer.Sanitize($"<p>before</p>{payload}<p>after</p>", PageUrl), StringComparison.Ordinal);
    }

    [Fact]
    public void MailtoLinks_AreKept()
    {
        Assert.Contains("href=\"mailto:editor@site.example\"", ArticleSanitizer.Sanitize("<a href=\"mailto:editor@site.example\">Mail</a>", PageUrl), StringComparison.Ordinal);
    }

    internal static void AssertOnlyAllowedMarkup(string html)
    {
        using var document = HtmlFragment.Parse(html);

        foreach (var node in document.Body!.Descendants())
        {
            Assert.False(node is IComment, $"Comment left in output: {html}");
            if (node is not IElement element)
            {
                continue;
            }

            Assert.True(ArticleSanitizer.AllowedTags.Contains(element.LocalName), $"<{element.LocalName}> left in output: {html}");
            foreach (var attribute in element.Attributes)
            {
                Assert.True(ArticleSanitizer.AllowedAttributes.Contains(attribute.Name), $"{attribute.Name}= left in output: {html}");
                if (attribute.Name is "href" or "src")
                {
                    Assert.True(
                        Uri.TryCreate(attribute.Value, UriKind.Absolute, out var url) && ArticleSanitizer.AllowedSchemes.Contains(url.Scheme),
                        $"Unsafe URL {attribute.Value} left in output: {html}");
                }
            }
        }
    }
}
