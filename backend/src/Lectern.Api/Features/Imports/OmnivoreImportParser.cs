using System.IO.Compression;
using System.Text.Json;

namespace Lectern.Api.Features.Imports;

/// <summary>
/// Parses Omnivore exports: either the full export ZIP (reading its <c>metadata*.json</c> files with a cap on
/// decompressed size) or a single extracted metadata JSON file.
/// </summary>
public sealed class OmnivoreImportParser : IImportParser
{
    public ImportSource Source => ImportSource.Omnivore;

    public ImportParseResult Parse(Stream stream)
    {
        // Copy to a seekable buffer only when needed; callers pass a bounded upload stream (<= 10 MB).
        var buffer = stream.CanSeek ? stream : CopyToMemory(stream);
        try
        {
            if (buffer.Length == 0)
            {
                return ImportParseResult.Fail("The Omnivore export file is empty.");
            }

            return LooksLikeZip(buffer) ? ParseZip(buffer) : ParseJsonStream(buffer);
        }
        finally
        {
            if (!ReferenceEquals(buffer, stream))
            {
                buffer.Dispose();
            }
        }
    }

    private static ImportParseResult ParseZip(Stream stream)
    {
        try
        {
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
            var jsonEntries = zip.Entries
                .Where(e => e.Name.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && !e.FullName.Contains("__MACOSX", StringComparison.Ordinal))
                .ToList();
            if (jsonEntries.Count == 0)
            {
                return ImportParseResult.Fail("No JSON metadata files were found inside this Omnivore ZIP archive.");
            }

            var items = new List<ImportedArticle>();
            long totalDecompressed = 0;
            foreach (var entry in jsonEntries)
            {
                using var entryStream = entry.Open();
                using var content = ReadCapped(entryStream, ref totalDecompressed);
                if (content is null)
                {
                    return ImportParseResult.Fail("The Omnivore archive is too large once decompressed.");
                }

                var result = ParseJsonStream(content);
                if (result.Error is not null)
                {
                    return result;
                }

                items.AddRange(result.Items!);
            }

            return ImportParseResult.Ok(items);
        }
        catch (InvalidDataException)
        {
            return ImportParseResult.Fail("This ZIP archive could not be opened.");
        }
    }

    private static ImportParseResult ParseJsonStream(Stream stream)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(stream);
        }
        catch (JsonException)
        {
            return ImportParseResult.Fail("This does not look like a valid Omnivore JSON export.");
        }

        using (document)
        {
            var array = document.RootElement.ValueKind switch
            {
                JsonValueKind.Array => document.RootElement,
                JsonValueKind.Object when document.RootElement.TryGetProperty("items", out var nested) && nested.ValueKind == JsonValueKind.Array => nested,
                _ => default,
            };
            if (array.ValueKind != JsonValueKind.Array)
            {
                return ImportParseResult.Fail("Expected a JSON list of articles in the Omnivore export.");
            }

            var items = new List<ImportedArticle>();
            foreach (var entry in array.EnumerateArray())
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

                var state = ImportParsing.ReadJsonString(entry, "state");
                var isArchived = string.Equals(state, "ARCHIVED", StringComparison.OrdinalIgnoreCase)
                    || ImportParsing.ReadJsonBool(entry, "isArchived");
                var isFavorite = ImportParsing.ReadJsonBool(entry, "isFavorite") || ImportParsing.ReadJsonBool(entry, "starred");
                items.Add(new ImportedArticle(
                    url.Trim(),
                    ImportParsing.NullIfBlank(ImportParsing.ReadJsonString(entry, "title")),
                    ImportParsing.ParseIsoDate(ImportParsing.ReadJsonString(entry, "savedAt")),
                    isArchived,
                    isFavorite,
                    ReadLabels(entry)));
            }

            return ImportParseResult.Ok(items);
        }
    }

    private static List<string> ReadLabels(JsonElement entry)
    {
        if (!entry.TryGetProperty("labels", out var labels) || labels.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var result = new List<string>();
        foreach (var label in labels.EnumerateArray())
        {
            if (label.ValueKind == JsonValueKind.String && ImportParsing.NullIfBlank(label.GetString()) is { } name)
            {
                result.Add(name);
            }
            else if (label.ValueKind == JsonValueKind.Object && ImportParsing.NullIfBlank(ImportParsing.ReadJsonString(label, "name")) is { } objectName)
            {
                result.Add(objectName);
            }
        }

        return result;
    }

    private static bool LooksLikeZip(Stream stream)
    {
        var position = stream.Position;
        Span<byte> header = stackalloc byte[4];
        var read = stream.Read(header);
        stream.Position = position;
        return read == 4 && header[0] == (byte)'P' && header[1] == (byte)'K' && header[2] is 3 or 5 && header[3] is 4 or 6;
    }

    /// <summary>Reads an archive entry while bounding total decompressed bytes across the whole ZIP against zip bombs.</summary>
    private static MemoryStream? ReadCapped(Stream entryStream, ref long totalDecompressed)
    {
        var output = new MemoryStream();
        var buffer = new byte[16 * 1024];
        int read;
        while ((read = entryStream.Read(buffer, 0, buffer.Length)) > 0)
        {
            totalDecompressed += read;
            if (totalDecompressed > ImportLimits.MaxDecompressedBytes)
            {
                output.Dispose();
                return null;
            }

            output.Write(buffer, 0, read);
        }

        output.Position = 0;
        return output;
    }

    private static MemoryStream CopyToMemory(Stream source)
    {
        var memory = new MemoryStream();
        source.CopyTo(memory);
        memory.Position = 0;
        return memory;
    }
}
