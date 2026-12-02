using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Lectern.Api.Features.Imports;

/// <summary>Limits on uploaded import files and batch execution.</summary>
public static class ImportLimits
{
    public const int MaxUploadBytes = 10 * 1024 * 1024;
    public const int MaxDecompressedBytes = 50 * 1024 * 1024;
    public const int MaxItemsPerImport = 25_000;
    public const int BatchSize = 200;
}

/// <summary>One link read from an export file, ready to be normalized and queued.</summary>
public sealed record ImportedArticle(
    string Url,
    string? Title,
    DateTimeOffset? SavedAt,
    bool IsArchived,
    bool IsFavorite,
    IReadOnlyList<string> Tags);

/// <summary>The parsed items of an upload, or a user-facing reason the file could not be read.</summary>
public sealed record ImportParseResult(IReadOnlyList<ImportedArticle>? Items, string? Error)
{
    public static ImportParseResult Ok(IReadOnlyList<ImportedArticle> items) => new(items, Error: null);
    public static ImportParseResult Fail(string error) => new(Items: null, error);
}

public interface IImportParser
{
    ImportSource Source { get; }
    ImportParseResult Parse(Stream stream);
}

/// <summary>Small date and tag helpers shared by the import parsers.</summary>
internal static class ImportParsing
{
    public static StreamReader OpenUtf8(Stream stream) =>
        new(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);

    public static string? NullIfBlank(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    public static DateTimeOffset? ParseUnixSeconds(string? text)
    {
        if (!long.TryParse(text?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds)
            || seconds is < 0 or > 4_102_444_800) // up to year 2100
        {
            return null;
        }

        return DateTimeOffset.FromUnixTimeSeconds(seconds);
    }

    public static DateTimeOffset? ParseIsoDate(string? text) =>
        DateTimeOffset.TryParse(
            text?.Trim(),
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out var parsed)
            ? parsed
            : null;

    public static IReadOnlyList<string> SplitTags(string? text, char separator) =>
        string.IsNullOrWhiteSpace(text)
            ? []
            : text.Split(separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public static bool ParseFlag(string? text)
    {
        var trimmed = text?.Trim();
        return string.Equals(trimmed, "true", StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, "1", StringComparison.Ordinal)
            || string.Equals(trimmed, "yes", StringComparison.OrdinalIgnoreCase);
    }

    public static string? ReadJsonString(JsonElement obj, string property) =>
        obj.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    public static bool ReadJsonBool(JsonElement obj, string property) =>
        obj.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.True;
}
