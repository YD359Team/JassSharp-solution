using System.Globalization;
using JassSharp.Syntax;

namespace JassSharp.Objects;

public sealed record ObjectDefinition(ObjectKind Kind, string BaseId, string Id,
    IReadOnlyList<ObjectField> Fields, string Symbol);

public static class ObjectDeclarations
{
    public static NsUnit ReadSource(string path, List<ObjectDefinition>? output = null, ObjectMetadata? metadata = null) =>
        Parse(File.ReadAllText(path), output, metadata);

    // Reuse ordinary const resolution and namespace rules after evaluating the initializer.
    public static NsUnit Parse(string source, List<ObjectDefinition>? output = null, ObjectMetadata? metadata = null)
    {
        var unit = new Parser(new Lexer(source).Lex()).ParseNamespace();
        if (!unit.Usings.Contains("Warcraft3_ObjectData")) return unit;

        HashSet<(ObjectKind, string)> ids = [];
        for (int i = 0; i < unit.Consts.Count; i++)
        {
            var constant = unit.Consts[i];
            if (constant.Value is not CallExpr
                { Callee: MemberExpr { Object: NameExpr { Name: "ObjectData" } } method } call)
                continue;
            if (constant.Type != "int" || !Enum.TryParse<ObjectKind>(method.Name, out var kind) ||
                call.Args.Count < 2)
                throw Error(call, "Expected const int Name = ObjectData.Kind('base', 'new1', ...);");
            string baseId = Raw(call.Args[0]);
            string id = Raw(call.Args[1]);
            if (!ids.Add((kind, id))) throw Error(call, $"Duplicate {kind} ID '{id}'.");
            List<ObjectField> fields = [];
            HashSet<(string, int, int)> keys = [];
            foreach (var argument in call.Args.Skip(2))
            {
                var field = ParseField(kind, argument);
                if (metadata?.ErrorFor(kind, baseId, field) is string message)
                    throw Error(argument, message);
                if (!keys.Add((field.Id, field.Level, field.Column)))
                    throw Error(argument, $"Duplicate field '{field.Id}' at level {field.Level}, column {field.Column}.");
                fields.Add(field);
            }
            output?.Add(new(kind, baseId, id, fields, unit.Name + "." + constant.Name));
            unit.Consts[i] = constant with { Value = new RawExpr(id, call.Line, call.Col) };
        }
        return unit;
    }

    private static ObjectField ParseField(ObjectKind kind, Expr expression)
    {
        if (expression is not CallExpr { Callee: NameExpr method } call)
            throw Error(expression, "Expected an object field initializer.");
        var args = call.Args;
        if (args.Count == 1)
        {
            return (kind, method.Name) switch
            {
                (ObjectKind.Unit, "Health") => new("uhpm", FieldType.Int, Integer(args[0])),
                (ObjectKind.Unit, "Mana") => new("umpm", FieldType.Int, Integer(args[0])),
                (ObjectKind.Unit, "GoldCost") => new("ugol", FieldType.Int, Integer(args[0])),
                (ObjectKind.Unit, "LumberCost") => new("ulum", FieldType.Int, Integer(args[0])),
                (ObjectKind.Unit, "Speed") => new("umvs", FieldType.Int, Integer(args[0])),
                (ObjectKind.Unit or ObjectKind.Item, "Name") => new("unam", FieldType.Text, Text(args[0])),
                (ObjectKind.Ability, "Name") => new("anam", FieldType.Text, Text(args[0])),
                (ObjectKind.Ability, "Levels") => new("alev", FieldType.Int, Integer(args[0])),
                _ => throw Error(call, $"Unknown {kind} field helper '{method.Name}'.")
            };
        }
        if (kind == ObjectKind.Ability && args.Count == 2 &&
            method.Name is "ManaCost" or "Cooldown" or "CastRange" or "Duration")
        {
            int rank = Integer(args[1]);
            if (rank < 1) throw Error(args[1], "Expected a positive ability level.");
            return method.Name switch
            {
                "ManaCost" => new("amcs", FieldType.Int, Integer(args[0]), rank),
                "Cooldown" => new("acdn", FieldType.Unreal, Real(args[0]), rank),
                "CastRange" => new("aran", FieldType.Unreal, Real(args[0]), rank),
                _ => new("adur", FieldType.Unreal, Real(args[0]), rank)
            };
        }
        if (args.Count < 2 || args.Count > 4 || !Enum.TryParse<FieldType>(method.Name, out var type))
            throw Error(call, "Expected Int, Real, Unreal or Text(field, value[, level[, column]]).");

        string field = Raw(args[0]);
        int level = args.Count > 2 ? Integer(args[2]) : 0;
        int column = args.Count > 3 ? Integer(args[3]) : 0;
        if (level < 0 || column < 0 || (args.Count > 2 &&
            kind is not (ObjectKind.Ability or ObjectKind.Doodad or ObjectKind.Upgrade)))
            throw Error(call, $"Invalid level or column for {kind}.");

        object value = type switch
        {
            FieldType.Int => Integer(args[1]),
            FieldType.Text => Text(args[1]),
            _ => Real(args[1])
        };
        return new(field, type, value, level, column);
    }

    private static ParseException Error(Expr e, string message) => new(message, e.Line, e.Col);
    private static string Raw(Expr e) => e is RawExpr { Id.Length: 4 } raw &&
        raw.Id.All(c => c >= ' ' && c <= '~') ? raw.Id :
        throw Error(e, "Expected a four-byte ASCII rawcode literal.");
    private static string Text(Expr e) => e is StrExpr s && !s.Text.Contains('\0') ? s.Text :
        throw Error(e, "Expected a string literal without NUL.");
    private static string Number(Expr e) => e switch
    {
        NumExpr n => n.Text,
        UnaryExpr { Op: "-", Inner: NumExpr n } => "-" + n.Text,
        _ => throw Error(e, "Expected a numeric literal.")
    };
    private static int Integer(Expr e) =>
        int.TryParse(Number(e), NumberStyles.Integer, CultureInfo.InvariantCulture, out int i)
            ? i : throw Error(e, "Expected a 32-bit decimal integer.");
    private static float Real(Expr e) =>
        float.TryParse(Number(e), NumberStyles.Float, CultureInfo.InvariantCulture, out float f) && float.IsFinite(f)
            ? f : throw Error(e, "Expected a finite real number.");

    public static IEnumerable<IGrouping<ObjectKind, ObjectDefinition>> Group(IEnumerable<ObjectDefinition> definitions)
    {
        var entries = definitions.ToList();
        var conflict = entries.GroupBy(d => (d.Kind, d.Id)).FirstOrDefault(g => g.Count() > 1);
        if (conflict != null)
            throw new InvalidDataException($"Duplicate {conflict.Key.Kind} '{conflict.Key.Id}': " +
                string.Join(", ", conflict.Select(d => d.Symbol)));
        return entries.GroupBy(d => d.Kind);
    }

    public static void WriteTables(IEnumerable<ObjectDefinition> definitions, string? source, string destination)
    {
        foreach (var group in Group(definitions))
        {
            string name = ObjectFile.FileName(group.Key);
            string? path = source == null ? null : Path.Combine(source, name);
            var file = path != null && File.Exists(path)
                ? ObjectFile.Read(group.Key, File.ReadAllBytes(path)) : new ObjectFile(group.Key);
            Merge(file, group);
            Directory.CreateDirectory(destination);
            File.WriteAllBytes(Path.Combine(destination, name), file.Write());
        }
    }

    public static void Merge(ObjectFile file, IEnumerable<ObjectDefinition> definitions)
    {
        foreach (var definition in definitions)
        {
            if (definition.Kind != file.Kind) throw new InvalidDataException("Object type mismatch.");
            bool original = definition.BaseId == definition.Id;
            var table = original ? file.Originals : file.Customs;
            var matches = table.Where(e => (original ? e.BaseId : e.CustomId) == definition.Id).ToArray();
            if (matches.Length > 1 || matches.Length == 1 && matches[0].BaseId != definition.BaseId)
                throw new InvalidDataException($"Conflicting base or duplicate object for {definition.Symbol}.");
            var entry = matches.FirstOrDefault();
            if (entry == null)
            {
                entry = new(definition.BaseId, original ? ObjectFile.Zero : definition.Id, []);
                table.Add(entry);
            }
            var defaults = entry.Sets.Where(s => s.Flags == 0).ToArray();
            if (defaults.Length > 1)
                throw new InvalidDataException($"Multiple default sets for {definition.Symbol}.");
            var set = defaults.FirstOrDefault();
            if (set == null)
            {
                set = new(0, []);
                entry.Sets.Add(set);
            }
            foreach (var field in definition.Fields)
            {
                int index = set.Fields.FindIndex(f => f.Id == field.Id &&
                    f.Level == field.Level && f.Column == field.Column);
                if (index < 0)
                    set.Fields.Add(field with { End = original ? entry.BaseId : ObjectFile.Zero });
                else
                {
                    var existing = set.Fields[index];
                    if (existing.Type != field.Type)
                        throw new InvalidDataException($"Field type conflict for {definition.Symbol}.{field.Id}.");
                    set.Fields[index] = field with { End = existing.End };
                }
            }
        }
    }
}
