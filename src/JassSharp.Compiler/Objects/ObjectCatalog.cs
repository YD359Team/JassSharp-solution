using System.Text;

namespace JassSharp.Objects;

public static class ObjectCatalog
{
    public static string FromFile(string path, MapStrings? strings = null)
    {
        string extension = Path.GetExtension(path);
        foreach (var kind in Enum.GetValues<ObjectKind>())
            if (string.Equals(extension, Path.GetExtension(ObjectFile.FileName(kind)), StringComparison.OrdinalIgnoreCase))
                return Generate(ObjectFile.Read(kind, File.ReadAllBytes(path)), strings);
        throw new InvalidDataException($"Unsupported object file extension '{extension}'.");
    }

    // Stable identifiers don't depend on localized names or TRIGSTR numbers.
    public static string Generate(ObjectFile file, MapStrings? strings = null)
    {
        string category = file.Kind switch
        {
            ObjectKind.Ability => "Abilities",
            ObjectKind.Buff => "Buffs",
            _ => file.Kind + "s"
        };
        var source = new StringBuilder().AppendLine($"namespace Map{category}").AppendLine("{");
        var entries = file.Originals.Select(e => (Id: e.BaseId, Entry: e))
            .Concat(file.Customs.Select(e => (Id: e.CustomId, Entry: e)));
        string nameField = file.Kind switch
        {
            ObjectKind.Ability => "anam", ObjectKind.Buff => "fnam", ObjectKind.Doodad => "dnam",
            ObjectKind.Destructible => "bnam", ObjectKind.Upgrade => "gnam", _ => "unam"
        };
        foreach (var (id, entry) in entries.DistinctBy(e => e.Id).OrderBy(e => e.Id, StringComparer.Ordinal))
        {
            var label = entry.Sets.OrderBy(s => s.Flags != 0).SelectMany(s => s.Fields)
                .FirstOrDefault(f => f.Id == nameField && f.Type == FieldType.Text)?.Value as string;
            if (label != null)
            {
                string text = (strings?.Resolve(label) ?? label).ReplaceLineEndings(" ");
                source.AppendLine("    // " + text);
            }
            string hex = Convert.ToHexString(Encoding.Latin1.GetBytes(id));
            string name = id.All(char.IsAsciiLetterOrDigit) ? "Id_" + id : "Hex_" + hex;
            string literal = id.All(c => c >= ' ' && c <= '~' && c != '\'') ? $"'{id}'" : "0x" + hex;
            source.AppendLine($"    const int {name} = {literal};");
        }
        return source.AppendLine("}").ToString();
    }
}
