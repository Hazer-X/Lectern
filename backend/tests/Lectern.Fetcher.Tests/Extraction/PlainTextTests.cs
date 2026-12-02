using Lectern.Fetcher.Extraction;

namespace Lectern.Fetcher.Tests.Extraction;

public sealed class PlainTextTests
{
    [Theory]
    [InlineData("<h1>Title</h1><p>First</p><p>Second</p>", "Title First Second")]
    [InlineData("<ul><li>one</li><li>two</li></ul>", "one two")]
    [InlineData("<table><tr><td>1</td><td>2</td></tr></table>", "1 2")]
    [InlineData("<p>line<br>break</p>", "line break")]
    [InlineData("<blockquote>Quote</blockquote>After", "Quote After")]
    [InlineData("<p><b>Hel</b>lo wor<em>ld</em>, <a href=\"https://x.example\">link</a>.</p>", "Hello world, link.")]
    [InlineData("<p>  lots\n of \t space  </p>", "lots of space")]
    [InlineData("", "")]
    public void BlockEdgesSeparateWords_InlineElementsDont(string html, string expected)
    {
        Assert.Equal(expected, PlainText.FromHtml(html));
    }

    [Fact]
    public void DeeplyNestedMarkup_DoesNotOverflowTheStack()
    {
        const int depth = 100_000;
        var html = string.Concat(Enumerable.Repeat("<span>", depth)) + "deep" + string.Concat(Enumerable.Repeat("</span>", depth));

        Assert.Equal("deep", PlainText.FromHtml(html));
    }

    [Theory]
    [InlineData(null, 10, null)]
    [InlineData("   ", 10, null)]
    [InlineData("  a \n b  ", 10, "a b")]
    [InlineData("abcdef", 3, "abc")]
    public void Limit_CollapsesWhitespaceAndCuts(string? value, int maxLength, string? expected)
    {
        Assert.Equal(expected, PlainText.Limit(value, maxLength));
    }

    [Fact]
    public void Limit_NeverSplitsASurrogatePair()
    {
        // "ab" + U+1F600 (two UTF-16 units); cutting at 3 would keep only the high surrogate.
        var limited = PlainText.Limit("ab\U0001F600", 3);

        Assert.Equal("ab", limited);
    }

    [Theory]
    [InlineData("", 0)]
    [InlineData("one", 1)]
    [InlineData("one two three", 3)]
    public void CountWords(string text, int expected)
    {
        Assert.Equal(expected, PlainText.CountWords(text));
    }
}
