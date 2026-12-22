using System.Text;

namespace JassSharp.Objects;

public enum ObjectKind { Unit, Item, Ability, Buff, Upgrade, Doodad, Destructible }
public enum FieldType { Int, Real, Unreal, Text }

// IDs are stored in reading order. Preserve every byte, including non-ASCII legacy IDs.
public sealed record ObjectField(string Id, FieldType Type, object Value,
    int Level = 0, int Column = 0, string End = ObjectFile.Zero);
public sealed record ObjectSet(int Flags, List<ObjectField> Fields);
public sealed record ObjectEntry(string BaseId, string CustomId, List<ObjectSet> Sets);

public sealed class ObjectFile(ObjectKind kind, int version = 2)
{
    public const string Zero = "\0\0\0\0";
    private static readonly UTF8Encoding Utf8 = new(false, true);
    public ObjectKind Kind { get; } = kind;
    public int Version { get; } = version is >= 1 and <= 3 ? version :
        throw new InvalidDataException($"Unsupported object file version {version}.");
    public List<ObjectEntry> Originals { get; } = [];
    public List<ObjectEntry> Customs { get; } = [];

    public static string FileName(ObjectKind kind) => "war3map." + (kind switch
    {
        ObjectKind.Unit => "w3u", ObjectKind.Item => "w3t", ObjectKind.Ability => "w3a",
        ObjectKind.Buff => "w3h", ObjectKind.Upgrade => "w3q", ObjectKind.Doodad => "w3d",
        ObjectKind.Destructible => "w3b", _ => throw new ArgumentOutOfRangeException(nameof(kind))
    });

    public bool HasLevels => Kind is ObjectKind.Ability or ObjectKind.Upgrade ||
                             Kind == ObjectKind.Doodad && Version >= 2;

    public static ObjectFile Read(ObjectKind kind, byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        using var reader = new BinaryReader(stream);
        var file = ReadTable(kind, reader, bytes);
        if (stream.Position != stream.Length) throw new InvalidDataException("Trailing object data.");
        return file;
    }

    // W3O embeds tables directly, without lengths or padding.
    internal static ObjectFile ReadTable(ObjectKind kind, BinaryReader reader, byte[] bytes)
    {
        Stream stream = reader.BaseStream;
        int Number() => reader.ReadInt32();
        int Count(int minimumBytes)
        {
            int count = Number();
            if (count < 0 || count > (stream.Length - stream.Position) / minimumBytes)
                throw new InvalidDataException($"Invalid record count {count} at offset {stream.Position - 4}.");
            return count;
        }
        string Id()
        {
            var id = reader.ReadBytes(4);
            if (id.Length != 4) throw new EndOfStreamException();
            return Encoding.Latin1.GetString(id);
        }
        string Text()
        {
            int start = (int)stream.Position;
            int end = Array.IndexOf(bytes, (byte)0, start);
            if (end < 0) throw new InvalidDataException("Unterminated object text.");
            stream.Position = end + 1;
            return Utf8.GetString(bytes, start, end - start);
        }

        try
        {
            var file = new ObjectFile(kind, Number());
            foreach (var table in new[] { file.Originals, file.Customs })
            {
                for (int i = Count(12); i > 0; i--)
                {
                    var entry = new ObjectEntry(Id(), Id(), []);
                    table.Add(entry);
                    for (int j = file.Version == 3 ? Count(8) : 1; j > 0; j--)
                    {
                        var set = new ObjectSet(file.Version == 3 ? Number() : 0, []);
                        entry.Sets.Add(set);
                        for (int k = Count(file.HasLevels ? 21 : 13); k > 0; k--)
                        {
                            string field = Id();
                            var type = (FieldType)Number();
                            int level = file.HasLevels ? Number() : 0;
                            int column = file.HasLevels ? Number() : 0;
                            object value = type switch
                            {
                                FieldType.Int => Number(),
                                FieldType.Real or FieldType.Unreal => reader.ReadSingle(),
                                FieldType.Text => Text(),
                                _ => throw new InvalidDataException($"Unknown type {(int)type} for {field}.")
                            };
                            set.Fields.Add(new(field, type, value, level, column, Id()));
                        }
                    }
                }
            }
            return file;
        }
        catch (Exception ex) when (ex is EndOfStreamException or DecoderFallbackException)
        {
            throw new InvalidDataException($"Invalid {FileName(kind)} at offset {stream.Position}.", ex);
        }
    }

    public byte[] Write()
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        void Id(string id)
        {
            if (id.Length != 4 || id.Any(c => c > 255))
                throw new InvalidDataException("Object IDs must contain four bytes.");
            writer.Write(Encoding.Latin1.GetBytes(id));
        }
        writer.Write(Version);
        foreach (var table in new[] { Originals, Customs })
        {
            writer.Write(table.Count);
            foreach (var entry in table)
            {
                Id(entry.BaseId);
                Id(entry.CustomId);
                if (Version == 3) writer.Write(entry.Sets.Count);
                else if (entry.Sets.Count != 1 || entry.Sets[0].Flags != 0)
                    throw new InvalidDataException("Multiple sets or flags require version 3.");
                foreach (var set in entry.Sets)
                {
                    if (Version == 3) writer.Write(set.Flags);
                    writer.Write(set.Fields.Count);
                    foreach (var field in set.Fields)
                    {
                        Id(field.Id);
                        writer.Write((int)field.Type);
                        if (HasLevels)
                        {
                            writer.Write(field.Level);
                            writer.Write(field.Column);
                        }
                        else if (field.Level != 0 || field.Column != 0)
                            throw new InvalidDataException($"{FileName(Kind)} v{Version} has no levels.");
                        switch (field.Type, field.Value)
                        {
                            case (FieldType.Int, int i): writer.Write(i); break;
                            case (FieldType.Real or FieldType.Unreal, float f): writer.Write(f); break;
                            case (FieldType.Text, string s) when !s.Contains('\0'):
                                writer.Write(Utf8.GetBytes(s));
                                writer.Write((byte)0);
                                break;
                            default: throw new InvalidDataException($"Invalid {field.Type} value for {field.Id}.");
                        }
                        Id(field.End);
                    }
                }
            }
        }
        return stream.ToArray();
    }
}
