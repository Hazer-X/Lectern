using System.Text;

namespace Lectern.Api.Features.Imports;

/// <summary>
/// Reads RFC 4180 CSV into header-indexed rows. Supports quoted fields, doubled quotes and embedded newlines.
/// </summary>
internal sealed class CsvTable
{
    private readonly Dictionary<string, int> _columns;

    private CsvTable(Dictionary<string, int> columns, IReadOnlyList<IReadOnlyList<string>> rows)
    {
        _columns = columns;
        Rows = rows;
    }

    public IReadOnlyList<IReadOnlyList<string>> Rows { get; }

    public bool HasColumn(string name) => _columns.ContainsKey(name);

    public string? Get(IReadOnlyList<string> row, string column) =>
        _columns.TryGetValue(column, out var index) && index < row.Count ? row[index] : null;

    public static CsvTable? Parse(TextReader reader)
    {
        var allRows = ReadRows(reader);
        if (allRows.Count == 0)
        {
            return null;
        }

        var header = allRows[0];
        var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < header.Count; i++)
        {
            var name = header[i].Trim();
            if (name.Length > 0 && !columns.ContainsKey(name))
            {
                columns[name] = i;
            }
        }

        if (columns.Count == 0)
        {
            return null;
        }

        var dataRows = allRows.Skip(1).Where(row => row.Any(cell => !string.IsNullOrWhiteSpace(cell))).ToList();
        return new CsvTable(columns, dataRows);
    }

    private static List<IReadOnlyList<string>> ReadRows(TextReader reader)
    {
        var rows = new List<IReadOnlyList<string>>();
        var row = new List<string>();
        var cell = new StringBuilder();
        var inQuotes = false;
        var atCellStart = true;

        int next;
        while ((next = reader.Read()) != -1)
        {
            var ch = (char)next;
            if (inQuotes)
            {
                if (ch == '"')
                {
                    if (reader.Peek() == '"')
                    {
                        reader.Read();
                        cell.Append('"');
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    cell.Append(ch);
                }

                continue;
            }

            if (atCellStart && ch == '"')
            {
                inQuotes = true;
                atCellStart = false;
            }
            else if (ch == ',')
            {
                row.Add(cell.ToString());
                cell.Clear();
                atCellStart = true;
            }
            else if (ch is '\r' or '\n')
            {
                if (ch == '\r' && reader.Peek() == '\n')
                {
                    reader.Read();
                }

                row.Add(cell.ToString());
                cell.Clear();
                if (row.Count > 1 || row[0].Length > 0)
                {
                    rows.Add(row);
                }

                row = [];
                atCellStart = true;
            }
            else
            {
                cell.Append(ch);
                atCellStart = false;
            }
        }

        if (row.Count > 0 || cell.Length > 0)
        {
            row.Add(cell.ToString());
            rows.Add(row);
        }

        return rows;
    }
}
