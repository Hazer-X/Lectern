using System.Buffers.Text;
using System.Text;
using Lectern.Api.Features.Articles;

namespace Lectern.Api.Tests.Articles;

public sealed class ArticleQueryPartsTests
{
    [Fact]
    public void Cursor_RoundTrips()
    {
        var cursor = new ArticleCursor(new DateTimeOffset(2026, 11, 1, 9, 30, 15, 123, TimeSpan.Zero).AddTicks(4560), 42);

        Assert.True(ArticleCursor.TryParse(cursor.ToString(), out var parsed));
        Assert.Equal(cursor, parsed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not base64 !")]
    [InlineData("12_34_56")]
    [InlineData("abc_1")]
    [InlineData("-5_1")]
    [InlineData("5_-1")]
    [InlineData("99999999999999999999_1")]
    [InlineData("3155378976000000000_1")] // one tick past DateTimeOffset.MaxValue
    public void Cursor_RejectsAnythingItDidNotWrite(string? raw)
    {
        // Values without '_' are passed as they are; the others are encoded like a real cursor.
        var value = raw?.Contains('_', StringComparison.Ordinal) == true ? Base64Url.EncodeToString(Encoding.UTF8.GetBytes(raw)) : raw;

        Assert.False(ArticleCursor.TryParse(value, out _));
    }

    [Fact]
    public void Cursor_RejectsOverlongInput() =>
        Assert.False(ArticleCursor.TryParse(new string('A', 65), out _));

    [Theory]
    [InlineData("learn rust", "+learn* +rust*")]
    [InlineData("  \"Rust\" (async) @home -tokio  ", "+Rust* +async* +home* +tokio*")]
    [InlineData("rust rust", "+rust*")]
    [InlineData("café 東京", "+café* +東京*")]
    [InlineData("a b c d e f g h i j k l", "+a* +b* +c* +d* +e* +f* +g* +h* +i* +j*")]
    [InlineData("!!! ***", null)]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    public void FullTextQuery_KeepsOnlyWords_EachRequiredAsAPrefix(string? input, string? expected) =>
        Assert.Equal(expected, FullTextQuery.From(input));
}
