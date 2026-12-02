using System.Text.Json;

namespace Lectern.Api.Features.Imports;

/// <summary>
/// Parses Instapaper's CSV export (<c>URL,Title,Selection,Folder,Timestamp,Tags</c>). Built-in folders map to
/// Archive/Favorites; custom folders become tags so organization is kept.
/// </summary>
public sealed class InstapaperImportParser : IImportParser
{
    public ImportSource Source => ImportSource.Instapaper;

    public ImportParseResult Parse(Stream stream)
    {
        using var reader = ImportParsing.OpenUtf8(stream);
        var table = CsvTable.Parse(reader);
        if (table is null || !table.HasColumn("URL"))
        {
            return ImportParseResult.Fail("This does not look like an Instapaper CSV export (missing a 'URL' column).");
        }

        var items = new List<ImportedArticle>(table.Rows.Count);
        foreach (var row in table.Rows)
        {
            var url = table.Get(row, "URL")?.Trim();
            if (string.IsNullOrEmpty(url))
            {
                continue;
            }

            var folder = ImportParsing.NullIfBlank(table.Get(row, "Folder"));
            var isArchived = string.Equals(folder, "Archive", StringComparison.OrdinalIgnoreCase);
            var isFavorite = string.Equals(folder, "Starred", StringComparison.OrdinalIgnoreCase);

            var tags = new List<string>(ParseTags(table.Get(row, "Tags")));
            if (folder is not null
                && !isArchived
                && !isFavorite
                && !string.Equals(folder, "Unread", StringComparison.OrdinalIgnoreCase))
            {
                tags.Add(folder);
            }

            items.Add(new ImportedArticle(
                url,
                ImportParsing.NullIfBlank(table.Get(row, "Title")),
                ImportParsing.ParseUnixSeconds(table.Get(row, "Timestamp")),
                isArchived,
                isFavorite,
                tags));
        }

        return ImportParseResult.Ok(items);
    }

    private static IReadOnlyList<string> ParseTags(string? raw)
    {
        var trimmed = raw?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return [];
        }

        // Newer Instapaper exports store Tags as a JSON array (["a","b"]).
        if (trimmed[0] == '[')
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<List<string>>(trimmed);
                if (parsed is not null)
                {
                    return parsed;
                }
            }
            catch (JsonException)
            {
                // Fall back to comma splitting below if the value wasn't valid JSON.
            }
        }

        return ImportParsing.SplitTags(trimmed, ',');
    }
}
