namespace Lectern.Api.Features.Export;

/// <summary>
/// Formats CSV cells per RFC 4180 and neutralizes spreadsheet formula injection by prefixing dangerous leading
/// characters (<c>=</c>, <c>+</c>, <c>-</c>, <c>@</c>, tab, carriage return) with a single quote.
/// </summary>
public static class CsvFormat
{
    public static string Cell(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var safe = NeedsFormulaEscape(value) ? "'" + value : value;
        if (safe.IndexOfAny([',', '"', '\r', '\n']) < 0)
        {
            return safe;
        }

        return "\"" + safe.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }

    public static string Row(params string?[] cells) => string.Join(',', cells.Select(Cell));

    private static bool NeedsFormulaEscape(string value)
    {
        if (value[0] is '\t' or '\r')
        {
            return true;
        }

        var trimmed = value.AsSpan().TrimStart();
        return trimmed.Length > 0 && trimmed[0] is '=' or '+' or '-' or '@';
    }
}
