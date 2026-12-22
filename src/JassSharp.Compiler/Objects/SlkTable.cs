using System.Globalization;
using System.Text;

namespace JassSharp.Objects;

// Sparse SYLK reader for World Editor metadata. B dimensions never allocate storage.
internal static class SlkTable
{
    public static IEnumerable<(int Row, Dictionary<string, string> Cells)> Read(string source)
    {
        using var reader = new StringReader(source.TrimStart('\uFEFF'));
        if (reader.ReadLine()?.Split(';')[0] != "ID")
            throw new InvalidDataException("SLK must start with ID.");
        var rows = new SortedDictionary<int, Dictionary<int, string>>();
        int x = 1, y = 1, line = 1;
        bool ended = false;
        while (reader.ReadLine() is string record)
        {
            line++;
            if (string.IsNullOrWhiteSpace(record)) continue;
            if (ended) throw new InvalidDataException($"SLK line {line}: record after E.");
            if (record == "E") { ended = true; continue; }
            if (!record.StartsWith("C;", StringComparison.Ordinal) &&
                !record.StartsWith("F;", StringComparison.Ordinal)) continue;

            string? value = null;
            foreach (string part in Fields(record))
            {
                if (part.Length == 0) continue;
                if (part[0] is 'X' or 'Y')
                {
                    if (!int.TryParse(part.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture,
                        out int coordinate) || coordinate < 1)
                        throw new InvalidDataException($"SLK line {line}: invalid coordinate {part}.");
                    if (part[0] == 'X') x = coordinate;
                    else y = coordinate;
                }
                else if (record[0] == 'C' && part[0] == 'K')
                {
                    value = part[1..];
                    if (value.StartsWith('"'))
                    {
                        if (value.Length < 2 || !value.EndsWith('"'))
                            throw new InvalidDataException($"SLK line {line}: unclosed string.");
                        value = value[1..^1].Replace("\"\"", "\"");
                    }
                }
            }
            if (value == null) continue;
            if (!rows.TryGetValue(y, out var row)) rows.Add(y, row = []);
            if (!row.TryAdd(x, value))
                throw new InvalidDataException($"SLK line {line}: duplicate cell X{x} Y{y}.");
        }
        if (!ended) throw new InvalidDataException("SLK missing E record.");
        if (!rows.Remove(1, out var header) ||
            !header.Values.Contains("ID", StringComparer.OrdinalIgnoreCase) ||
            !header.Values.Contains("type", StringComparer.OrdinalIgnoreCase))
            throw new InvalidDataException("SLK row 1 must contain ID and type.");
        if (header.Values.Distinct(StringComparer.OrdinalIgnoreCase).Count() != header.Count)
            throw new InvalidDataException("Duplicate SLK header.");
        foreach (var (number, row) in rows)
        {
            Dictionary<string, string> cells = new(StringComparer.OrdinalIgnoreCase);
            foreach (var (column, text) in row)
                if (header.TryGetValue(column, out var name)) cells.Add(name, text);
            yield return (number, cells);
        }
    }

    private static IEnumerable<string> Fields(string record)
    {
        var field = new StringBuilder();
        for (int i = 2; i < record.Length; i++)
        {
            if (record[i] != ';') field.Append(record[i]);
            else if (i + 1 < record.Length && record[i + 1] == ';')
            {
                field.Append(';');
                i++;
            }
            else
            {
                yield return field.ToString();
                field.Clear();
            }
        }
        yield return field.ToString();
    }
}
