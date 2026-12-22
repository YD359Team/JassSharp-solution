using System.Globalization;
using System.Text;

namespace JassSharp.Objects;

/// <summary>Reads World Editor STRING blocks. Comments inside blocks are literal text.</summary>
public sealed class MapStrings
{
    private readonly Dictionary<int, string> values = [];

    public static MapStrings FromFile(string path) =>
        Parse(File.ReadAllText(path, new UTF8Encoding(false, true)));

    public static MapStrings Parse(string source)
    {
        var table = new MapStrings();
        using var reader = new StringReader(source.TrimStart('\uFEFF'));
        int line = 0;
        string? Next()
        {
            line++;
            return reader.ReadLine();
        }
        string? NextHeader()
        {
            while (Next() is string raw)
            {
                var text = raw.Trim();
                if (text.Length != 0 && !text.StartsWith("//", StringComparison.Ordinal)) return text;
            }
            return null;
        }
        while (NextHeader() is string header)
        {
            string[] parts = header.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2 || parts[0] != "STRING" ||
                !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int id))
                throw new InvalidDataException($"WTS line {line}: expected STRING and an integer ID.");
            if (NextHeader() != "{") throw new InvalidDataException($"WTS line {line}: expected opening brace.");
            List<string> lines = [];
            while (true)
            {
                var raw = Next() ?? throw new InvalidDataException($"WTS line {line}: unclosed STRING {id}.");
                if (raw.Trim() == "}") break;
                lines.Add(raw);
            }
            if (!table.values.TryAdd(id, string.Join("\n", lines)))
                throw new InvalidDataException($"WTS line {line}: duplicate STRING {id}.");
        }
        return table;
    }

    public string Resolve(string value)
    {
        const string prefix = "TRIGSTR_";
        if (value.StartsWith(prefix, StringComparison.Ordinal) &&
            int.TryParse(value.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int id)
            && values.TryGetValue(id, out string? text))
            return text;
        return value;
    }
}
