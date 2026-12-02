using Lectern.Fetcher.Extraction;

namespace Lectern.Fetcher.Tests.Extraction;

public sealed class ContentCleanerTests
{
    private static readonly Uri PageUrl = new("https://site.example/posts/1");

    [Theory]
    [InlineData("<img src=\"data:image/gif;base64,R0lGOD\" data-src=\"/a.jpg\">", "https://site.example/a.jpg")]
    [InlineData("<img data-original=\"a.jpg\">", "https://site.example/posts/a.jpg")]
    [InlineData("<img srcset=\"/s.jpg 480w, /l.jpg 1200w, /m.jpg 800w\">", "https://site.example/l.jpg")]
    [InlineData("<img src=\"data:image/gif;base64,R0lGOD\" data-srcset=\"/1x.jpg 1x, /2x.jpg 2x\">", "https://site.example/2x.jpg")]
    [InlineData("<img src=\"//cdn.example/p.jpg\">", "https://cdn.example/p.jpg")]
    [InlineData("<img src=\"/real.jpg\" srcset=\"/other.jpg 2x\">", "https://site.example/real.jpg")]
    // Commas inside CDN URLs belong to the URL, not the srcset list.
    [InlineData(
        "<img srcset=\"https://cdn.example/fetch/w_424,c_limit,f_auto/a.jpg 424w, https://cdn.example/fetch/w_848,c_limit,f_auto/a.jpg 848w\">",
        "https://cdn.example/fetch/w_848,c_limit,f_auto/a.jpg")]
    [InlineData("<img srcset=\"/a.jpg, /b.jpg 2x\">", "https://site.example/b.jpg")]
    [InlineData("<img srcset=\"/only.jpg\">", "https://site.example/only.jpg")]
    // An unusable lazy source falls back to the next candidate instead of dropping the image.
    [InlineData("<img data-src=\"data:image/gif;base64,R0lGOD\" src=\"/real.jpg\">", "https://site.example/real.jpg")]
    [InlineData("<img data-src=\"javascript:x\" srcset=\"/s.jpg 1x\">", "https://site.example/s.jpg")]
    public void Images_GetARealAbsoluteSource(string image, string expectedSource)
    {
        Assert.Contains($"src=\"{expectedSource}\"", ContentCleaner.Clean($"<p>{image}</p>", PageUrl), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("<img src=\"data:image/gif;base64,R0lGOD\">")]
    [InlineData("<img>")]
    [InlineData("<img src=\"javascript:alert(1)\">")]
    [InlineData("<img srcset=\"\">")]
    [InlineData("<img srcset=\" , \">")]
    public void ImagesWithoutAUsableSource_AreRemoved(string image)
    {
        Assert.DoesNotContain("<img", ContentCleaner.Clean($"<p>Text {image}</p>", PageUrl), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/about", "https://site.example/about")]
    [InlineData("../other", "https://site.example/other")]
    [InlineData("#notes", "https://site.example/posts/1#notes")]
    [InlineData("mailto:a@site.example", "mailto:a@site.example")]
    public void Links_BecomeAbsolute(string href, string expected)
    {
        Assert.Contains($"href=\"{expected}\"", ContentCleaner.Clean($"<p><a href=\"{href}\">link</a></p>", PageUrl), StringComparison.Ordinal);
    }

    [Fact]
    public void LinksWithUnsafeSchemes_LoseTheirHref_ButKeepTheirText()
    {
        var html = ContentCleaner.Clean("<p><a href=\"javascript:alert(1)\">click me</a></p>", PageUrl);

        Assert.DoesNotContain("href", html, StringComparison.Ordinal);
        Assert.Contains("click me", html, StringComparison.Ordinal);
    }

    [Fact]
    public void EmptyElements_AreRemoved_ButImagesAndTableCellsStay()
    {
        var html = ContentCleaner.Clean(
            "<div><p> </p><p><span></span></p></div><p><img src=\"/a.jpg\"></p><table><tr><td></td><td>x</td></tr></table><p>Text</p>",
            PageUrl);

        Assert.Equal("<p><img src=\"https://site.example/a.jpg\"></p><table><tbody><tr><td></td><td>x</td></tr></tbody></table><p>Text</p>", html);
    }

    [Fact]
    public void ActiveContent_IsRemovedWithItsContents()
    {
        var html = ContentCleaner.Clean("<p>Text</p><script>tracker()</script><noscript><img src=\"/pixel.gif\"></noscript>", PageUrl);

        Assert.Equal("<p>Text</p>", html);
    }
}
