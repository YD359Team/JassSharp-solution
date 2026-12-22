using System.Text;

namespace JassSharp.Objects;

public static class ObjectCatalog
{
    public static string FromFile(string path)
    {
        string extension = Path.GetExtension(path);
        foreach (var kind in Enum.GetValues<ObjectKind>())
            if (string.Equals(extension, Path.GetExtension(ObjectFile.FileName(kind)), StringComparison.OrdinalIgnoreCase))
                return Generate(ObjectFile.Read(kind, File.ReadAllBytes(path)));
        throw new InvalidDataException($"Unsupported object file extension '{extension}'.");
    }

    // Stable identifiers don't depend on localized names or TRIGSTR numbers.
    public static string Generate(ObjectFile file)
    {
        string category = file.Kind switch
        {
            ObjectKind.Ability => "Abilities",
            ObjectKind.Buff => "Buffs",
            _ => file.Kind + "s"
        };
        var source = new StringBuilder().AppendLine($"namespace Map{category}").AppendLine("{");
        var ids = file.Originals.Select(e => e.BaseId).Concat(file.Customs.Select(e => e.CustomId));
        foreach (string id in ids.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            string hex = Convert.ToHexString(Encoding.Latin1.GetBytes(id));
            string name = id.All(char.IsAsciiLetterOrDigit) ? "Id_" + id : "Hex_" + hex;
            string literal = id.All(c => c >= ' ' && c <= '~' && c != '\'') ? $"'{id}'" : "0x" + hex;
            source.AppendLine($"    const int {name} = {literal};");
        }
        return source.AppendLine("}").ToString();
    }
}
