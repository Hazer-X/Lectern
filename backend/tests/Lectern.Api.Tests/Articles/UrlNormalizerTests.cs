using Lectern.Api.Features.Articles;

namespace Lectern.Api.Tests.Articles;

public sealed class UrlNormalizerTests
{
    [Theory]
    [InlineData("https://Example.COM/Path/Page", "https://example.com/Path/Page")]
    [InlineData("https://example.com/post#comments", "https://example.com/post")]
    [InlineData("https://example.com:443/post", "https://example.com/post")]
    [InlineData("http://example.com:80/post", "http://example.com/post")]
    [InlineData("https://example.com:8443/post", "https://example.com:8443/post")]
    [InlineData("https://example.com/post?utm_source=x&id=7&UTM_MEDIUM=y&fbclid=abc&gclid=1", "https://example.com/post?id=7")]
    [InlineData("https://example.com/post?b=2&a=1", "https://example.com/post?b=2&a=1")]
    [InlineData("https://example.com/post?utm_campaign=spring", "https://example.com/post")]
    [InlineData("  https://example.com/post  ", "https://example.com/post")]
    [InlineData("example.com/post", "https://example.com/post")]
    [InlineData("https://bücher.example/regal", "https://xn--bcher-kva.example/regal")]
    [InlineData("example.com/share?url=https://other.example/post", "https://example.com/share?url=https://other.example/post")]
    [InlineData("https://example.com/?100%=ok", "https://example.com/?100%25=ok")]
    [InlineData("https://example.com/?a%2=1&utm_source=x", "https://example.com/?a%252=1")]
    [InlineData("https://example.com/?%zz&b=2", "https://example.com/?%25zz&b=2")]
    public void Normalizes(string input, string expected)
    {
        Assert.Equal(expected, UrlNormalizer.Normalize(input)?.AbsoluteUri);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("javascript:alert(1)")]
    [InlineData("ftp://example.com/file")]
    [InlineData("file:///etc/passwd")]
    [InlineData("mailto:someone@example.com")]
    [InlineData("data:text/html,<script>alert(1)</script>")]
    [InlineData("https://user:secret@example.com/post")]
    [InlineData("https://")]
    public void RejectsUnusableLinks(string? input)
    {
        Assert.Null(UrlNormalizer.Normalize(input));
    }

    [Fact]
    public void RejectsOverlongLinks()
    {
        Assert.Null(UrlNormalizer.Normalize("https://example.com/" + new string('a', UrlNormalizer.MaxLength)));
    }

    [Fact]
    public void EquivalentLinks_HaveTheSameHash()
    {
        var plain = UrlNormalizer.Normalize("https://example.com/post")!;
        var decorated = UrlNormalizer.Normalize("https://EXAMPLE.com:443/post?utm_source=newsletter#top")!;

        Assert.Equal(UrlNormalizer.Hash(plain), UrlNormalizer.Hash(decorated));
        Assert.NotEqual(UrlNormalizer.Hash(plain), UrlNormalizer.Hash(UrlNormalizer.Normalize("https://example.com/other")!));
    }
}
