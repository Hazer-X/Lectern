using System.Text.Json;

namespace Lectern.Api.Features.Imports;

/// <summary>
/// Parses Lectern's own JSON and CSV exports so an export can be re-imported with its metadata and tags intact.
/// </summary>
public sealed class LecternImportParser : IImportParser
{
    public ImportSource Source => ImportSource.Lectern;

    public ImportParseResult Parse(Stream stream)
    {
        using var reader = ImportParsing.OpenUtf8(stream);
        var text = reader.ReadToEnd();
        var trimmed = text.TrimStart();
        if (trimmed.Length == 0)
        {
            return ImportParseResult.Fail("The Lectern export file is empty.");
        }

        return trimmed[0] == '{' ? ParseJson(text) : ParseCsv(text);
    }

    private static ImportParseResult ParseJson(string text)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(text);
        }
        catch (JsonException)
        {
            return ImportParseResult.Fail("This does not look like a valid Lectern JSON export.");
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("articles", out var articles)
                || articles.ValueKind != JsonValueKind.Array)
            {
                return ImportParseResult.Fail("This JSON file is missing the 'articles' list from a Lectern export.");
            }

            var items = new List<ImportedArticle>();
            foreach (var entry in articles.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                var url = ImportParsing.ReadJsonString(entry, "url");
                if (string.IsNullOrWhiteSpace(url))
                {
                    continue;
                }

                var tags = new List<string>();
                if (entry.TryGetProperty("tags", out var tagArray) && tagArray.ValueKind == JsonValueKind.Array)
                {
                    foreach (var tag in tagArray.EnumerateArray())
                    {
                        if (tag.ValueKind == JsonValueKind.String && ImportParsing.NullIfBlank(tag.GetString()) is { } name)
                        {
                            tags.Add(name);
                        }
                    }
                }

                items.Add(new ImportedArticle(
                    url.Trim(),
                    ImportParsing.NullIfBlank(ImportParsing.ReadJsonString(entry, "title")),
                    ImportParsing.ParseIsoDate(ImportParsing.ReadJsonString(entry, "savedAt")),
                    ImportParsing.ReadJsonBool(entry, "isArchived"),
                    ImportParsing.ReadJsonBool(entry, "isFavorite"),
                    tags));
            }

            return ImportParseResult.Ok(items);
        }
    }

    private static ImportParseResult ParseCsv(string text)
    {
        using var reader = new StringReader(text);
        var table = CsvTable.Parse(reader);
        if (table is null || !table.HasColumn("url"))
        {
            return ImportParseResult.Fail("This does not look like a Lectern JSON or CSV export.");
        }

        var items = new List<ImportedArticle>(table.Rows.Count);
        foreach (var row in table.Rows)
        {
            var url = table.Get(row, "url")?.Trim();
            if (string.IsNullOrEmpty(url))
            {
                continue;
            }

            var title = ImportParsing.NullIfBlank(UnescapeFormulaPrefix(table.Get(row, "title")));
            var tags = ImportParsing.SplitTags(UnescapeFormulaPrefix(table.Get(row, "tags")), '|');
            items.Add(new ImportedArticle(
                url,
                title,
                ImportParsing.ParseIsoDate(table.Get(row, "saved_at")),
                ImportParsing.ParseFlag(table.Get(row, "archived")),
                ImportParsing.ParseFlag(table.Get(row, "favorite")),
                tags));
        }

        return ImportParseResult.Ok(items);
    }

    /// <summary>Reverses CSV formula-injection escaping (<c>'=...</c>) when re-importing a Lectern CSV.</summary>
    private static string? UnescapeFormulaPrefix(string? value)
    {
        if (string.IsNullOrEmpty(value) || value[0] != '\'' || value.Length == 1)
        {
            return value;
        }

        var second = value[1];
        if (second is '\t' or '\r')
        {
            return value[1..];
        }

        var rest = value.AsSpan(1).TrimStart();
        return rest.Length > 0 && rest[0] is '=' or '+' or '-' or '@' ? value[1..] : value;
    }
}
