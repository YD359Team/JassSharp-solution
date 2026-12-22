using System.Globalization;
using System.Text;
using System.Text.Json;

namespace JassSharp.Objects;

public sealed class ObjectMetadata
{
    private sealed record Rule(string Name, string Type, int? Column, int? Repeat, string[] Include, string[] Exclude,
        bool ForUnits, bool ForItems);

    private readonly Dictionary<ObjectKind, Dictionary<string, Rule>> tables = [];

    public static ObjectMetadata Load(string project, string? configName = null)
    {
        string config = Path.Combine(project, configName ?? "jasssharp.json");
        if (!File.Exists(config)) return new();
        using var document = JsonDocument.Parse(File.ReadAllText(config));
        return Load(project, document.RootElement);
    }

    public static ObjectMetadata Load(string project, JsonElement root)
    {
        var metadata = new ObjectMetadata();
        if (!root.TryGetProperty("objectMetadata", out var paths)) return metadata;
        if (paths.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("objectMetadata must map object kinds to SLK paths.");
        foreach (var entry in paths.EnumerateObject())
        {
            if (!Enum.TryParse<ObjectKind>(entry.Name, out var kind) || kind.ToString() != entry.Name ||
                !Enum.IsDefined(kind) || entry.Value.ValueKind != JsonValueKind.String ||
                string.IsNullOrWhiteSpace(entry.Value.GetString()))
                throw new InvalidDataException($"Invalid objectMetadata entry '{entry.Name}'.");
            string path = Path.Combine(project, entry.Value.GetString()!);
            try
            {
                metadata.Add(kind, File.ReadAllText(path, new UTF8Encoding(false, true)));
            }
            catch (InvalidDataException ex)
            {
                throw new InvalidDataException($"{path}: {ex.Message}", ex);
            }
        }
        return metadata;
    }

    public void Add(ObjectKind kind, string source)
    {
        Dictionary<string, Rule> rules = new(StringComparer.Ordinal);
        foreach (var (row, cells) in SlkTable.Read(source))
        {
            string Cell(string name) => cells.GetValueOrDefault(name, "").Trim();
            int? Number(string name) => Cell(name) is "" or "-" ? null :
                int.TryParse(Cell(name), NumberStyles.None, CultureInfo.InvariantCulture, out int n)
                ? n : throw new InvalidDataException($"SLK row {row}: invalid {name}.");
            string[] Ids(string name) => Cell(name) is "" or "-" or "_" ? [] :
                Cell(name).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            string id = Cell("ID");
            string type = Cell("type");
            if (id.Length == 0 || type.Length == 0)
                throw new InvalidDataException($"SLK row {row}: missing ID or type.");
            // The shared UnitMetaData table may omit entire flag columns in custom exports.
            // An absent flag is not an explicit grant when other unit flags are present.
            bool? Flag(string name) => Cell(name).ToUpperInvariant() switch
            {
                "" or "-" => null,
                "1" or "TRUE" => true,
                "0" or "FALSE" => false,
                _ => throw new InvalidDataException($"SLK row {row}: invalid {name}.")
            };
            bool?[] flags = kind == ObjectKind.Unit ? [Flag("useUnit"), Flag("useHero"), Flag("useBuilding")] : [];
            bool units = flags.All(f => f == null) || flags.Contains(true);
            var rule = new Rule(Cell("field"), type, Number("data"), Number("repeat"), Ids("useSpecific"),
                Ids("notSpecific"), units, kind != ObjectKind.Item || Flag("useItem") != false);
            if (!rules.TryAdd(id, rule))
                throw new InvalidDataException($"SLK row {row}: duplicate field '{id}'.");
        }
        if (rules.Count == 0 || !tables.TryAdd(kind, rules))
            throw new InvalidDataException($"Empty or duplicate metadata table for {kind}.");
    }

    private static bool Applies(Rule rule, ObjectKind kind, string baseId) =>
        (rule.Include.Length == 0 || rule.Include.Contains(baseId)) && !rule.Exclude.Contains(baseId) &&
        (kind != ObjectKind.Unit || rule.ForUnits) && (kind != ObjectKind.Item || rule.ForItems);

    private static FieldType? Storage(Rule rule) => rule.Type.ToLowerInvariant() switch
        {
            "int" or "bool" => FieldType.Int,
            "real" => FieldType.Real,
            "unreal" => FieldType.Unreal,
            "string" or "char" or "model" or "icon" or "soundlabel" or "orderstring" => FieldType.Text,
            var type when type.EndsWith("list", StringComparison.Ordinal) => FieldType.Text,
            _ => null // Custom editor types have no universal mapping to a binary field type.
        };

    public sealed record FieldHint(string Id, string Name, string Storage, bool Leveled, int Column);

    public IEnumerable<FieldHint> Fields(ObjectKind kind, string baseId)
    {
        if (!tables.TryGetValue(kind, out var rules)) yield break;
        foreach (var (id, rule) in rules.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            if (!Applies(rule, kind, baseId) || Storage(rule) is not FieldType type ||
                id.Length != 4 || !id.All(c => char.IsAsciiLetterOrDigit(c) || c == '_')) continue;
            bool extended = kind is ObjectKind.Ability or ObjectKind.Upgrade or ObjectKind.Doodad;
            yield return new(id, rule.Name, type.ToString(), extended && rule.Repeat > 0,
                extended ? rule.Column ?? 0 : 0);
        }
    }

    public string? ErrorFor(ObjectKind kind, string baseId, ObjectField field)
    {
        if (!tables.TryGetValue(kind, out var rules)) return null;
        string label = $"{kind} '{baseId}' field '{field.Id}'";
        if (!rules.TryGetValue(field.Id, out var rule)) return $"{label} is missing from SLK metadata.";
        if (!Applies(rule, kind, baseId))
            return $"{label} is not applicable according to SLK metadata.";

        var expected = Storage(rule);
        if (expected != null && field.Type != expected)
            return $"{label} expects {expected}, got {field.Type}.";
        if (rule.Column is int column && field.Column != column)
            return $"{label} expects data column {column}, got {field.Column}.";
        // repeat is a storage layout hint, not a cap on the number of ability levels.
        if (kind == ObjectKind.Ability && rule.Repeat is int repeat &&
            (repeat == 0) != (field.Level == 0))
            return $"{label} expects " + (repeat == 0 ? "level 0." : "a positive level.");
        return null;
    }
}
