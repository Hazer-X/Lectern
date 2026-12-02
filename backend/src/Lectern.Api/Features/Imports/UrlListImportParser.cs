namespace Lectern.Api.Features.Imports;

/// <summary>Parses a plain text list of links, one per line. Blank lines and <c>#</c> comments are skipped.</summary>
public sealed class UrlListImportParser : IImportParser
{
    public ImportSource Source => ImportSource.UrlList;

    public ImportParseResult Parse(Stream stream)
    {
        using var reader = ImportParsing.OpenUtf8(stream);
        var items = new List<ImportedArticle>();
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            var trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed[0] == '#')
            {
                continue;
            }

            items.Add(new ImportedArticle(trimmed, Title: null, SavedAt: null, IsArchived: false, IsFavorite: false, Tags: []));
        }

        return items.Count == 0
            ? ImportParseResult.Fail("No links were found in this file.")
            : ImportParseResult.Ok(items);
    }
}
