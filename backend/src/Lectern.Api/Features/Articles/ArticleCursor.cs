using System.Buffers.Text;
using System.Globalization;
using System.Text;

namespace Lectern.Api.Features.Articles;

/// <summary>
/// Position in a list ordered newest saved first: the last article of a page. The next page starts strictly after it,
/// so articles saved while someone scrolls never shift the pages they haven't loaded yet.
/// </summary>
public readonly record struct ArticleCursor(DateTimeOffset SavedAt, long Id)
{
    /// <summary>Opaque to clients: they pass it back unchanged.</summary>
    public override string ToString() =>
        Base64Url.EncodeToString(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{SavedAt.UtcTicks}_{Id}")));

    public static bool TryParse(string? value, out ArticleCursor cursor)
    {
        cursor = default;
        if (string.IsNullOrEmpty(value) || value.Length > 64)
        {
            return false;
        }

        try
        {
            var parts = Encoding.UTF8.GetString(Base64Url.DecodeFromChars(value)).Split('_');
            if (parts.Length != 2
                || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
                || !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var id)
                || ticks > DateTimeOffset.MaxValue.UtcTicks)
            {
                return false;
            }

            cursor = new ArticleCursor(new DateTimeOffset(ticks, TimeSpan.Zero), id);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
