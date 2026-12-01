using System.Text;
using Lectern.Fetcher.Extraction;

namespace Lectern.Fetcher.Tests.Extraction;

public sealed class ArticleExtractorTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task BlogPost_KeepsTheArticle_DropsTheChrome_AndReadsMetadata()
    {
        var article = await ExtractFixtureAsync("blog-post.html", "https://green-corner.example/posts/balcony-tomatoes");

        Assert.Equal("Growing tomatoes on a small balcony", article.Title);
        Assert.Equal("Mira Holt", article.Byline);
        Assert.Equal("Green Corner", article.SiteName);
        Assert.Equal("en", article.Language);
        Assert.Equal(new DateTimeOffset(2024, 5, 14, 9, 30, 0, TimeSpan.Zero), article.PublishedAt);
        Assert.Equal("https://green-corner.example/images/tomatoes-hero.jpg", article.LeadImageUrl);
        Assert.Equal("https://green-corner.example/posts/balcony-tomatoes", article.CanonicalUrl);

        Assert.Contains("a sunny corner, a deep pot and a little patience", article.Text, StringComparison.Ordinal);
        Assert.Contains("the birds left them alone", article.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("Shop our seeds", article.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("Subscribe to our newsletter", article.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("tracking", article.Html, StringComparison.Ordinal);

        Assert.Contains("src=\"https://green-corner.example/images/seedlings.jpg\"", article.Html, StringComparison.Ordinal);
        Assert.Contains("href=\"https://green-corner.example/posts/compost-basics\"", article.Html, StringComparison.Ordinal);
        ArticleSanitizerTests.AssertOnlyAllowedMarkup(article.Html);

        Assert.InRange(article.WordCount, 250, 400);
        Assert.Equal(Math.Max(1, (int)Math.Round(article.WordCount / 238.0)), article.ReadingMinutes);
    }

    [Fact]
    public async Task NewsPage_LosesAdsBannersSidebarsAndComments()
    {
        var article = await ExtractFixtureAsync("news-with-ads.html", "https://riverside-daily.example/news/cycle-lanes");

        Assert.Contains("four kilometres of protected cycle lanes", article.Text, StringComparison.Ordinal);
        Assert.Contains("bus routes will not be affected", article.Text, StringComparison.Ordinal);
        foreach (var junk in new[] { "CHEAP WATCHES", "We use cookies", "Related stories", "First! This is great news", "all rights reserved" })
        {
            Assert.DoesNotContain(junk, article.Text, StringComparison.Ordinal);
        }

        ArticleSanitizerTests.AssertOnlyAllowedMarkup(article.Html);
    }

    [Fact]
    public async Task LazyImages_GetRealAbsoluteSources()
    {
        var article = await ExtractFixtureAsync("lazy-images.html", "https://photos.example/blog/mountain-week");

        Assert.Contains("src=\"https://photos.example/img/day-one.jpg\"", article.Html, StringComparison.Ordinal);
        Assert.Contains("src=\"https://photos.example/img/day-three-1200.jpg\"", article.Html, StringComparison.Ordinal);
        Assert.Contains("src=\"https://cdn.example/photos/last-day.jpg\"", article.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("data:", article.Html, StringComparison.Ordinal);
        ArticleSanitizerTests.AssertOnlyAllowedMarkup(article.Html);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("windows-1252")]
    public async Task NonUtf8Pages_AreDecoded(string? headerCharset)
    {
        var paragraph = "Le café du coin sert un thé à la menthe, et la crème brûlée est « délicieuse », naïve et très appréciée. ";
        var html = $"<html><head><meta charset=\"windows-1252\"><title>Café</title></head><body><article><h1>Café</h1>"
            + string.Concat(Enumerable.Repeat($"<p>{paragraph}{paragraph}</p>", 5)) + "</article></body></html>";
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var bytes = Encoding.GetEncoding(1252).GetBytes(html);

        var result = await ArticleExtractor.ExtractAsync(bytes, headerCharset, new Uri("https://cafe.example/menu"), Ct);

        var article = Assert.IsType<ExtractionResult.Extracted>(result).Article;
        Assert.Contains("crème brûlée est « délicieuse », naïve", article.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PagesWithoutAnArticle_AreUnextractable()
    {
        var result = await ArticleExtractor.ExtractAsync(
            Encoding.UTF8.GetBytes("<html><body><nav><a href=\"/\">Home</a></nav><p>Hi</p></body></html>"),
            charset: null,
            new Uri("https://site.example/"),
            Ct);

        Assert.IsType<ExtractionResult.Unextractable>(result);
    }

    private static async Task<ExtractedArticle> ExtractFixtureAsync(string fixture, string url)
    {
        var bytes = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture), Ct);
        var result = await ArticleExtractor.ExtractAsync(bytes, charset: null, new Uri(url), Ct);
        return Assert.IsType<ExtractionResult.Extracted>(result).Article;
    }
}
