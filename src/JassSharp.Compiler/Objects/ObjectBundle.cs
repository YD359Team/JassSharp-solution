namespace JassSharp.Objects;

/// <summary>Object Editor export (.w3o v1). The wire order differs from ObjectKind.</summary>
public sealed class ObjectBundle
{
    private static readonly ObjectKind[] Order =
    [
        ObjectKind.Unit, ObjectKind.Item, ObjectKind.Destructible, ObjectKind.Doodad,
        ObjectKind.Ability, ObjectKind.Buff, ObjectKind.Upgrade
    ];

    private readonly Dictionary<ObjectKind, ObjectFile> tables = [];
    public IReadOnlyDictionary<ObjectKind, ObjectFile> Tables => tables;

    public void Add(ObjectFile table)
    {
        if (!Order.Contains(table.Kind) || !tables.TryAdd(table.Kind, table))
            throw new InvalidDataException($"Invalid or duplicate table {table.Kind}.");
    }

    public static ObjectBundle Read(byte[] data)
    {
        using var stream = new MemoryStream(data, writable: false);
        using var reader = new BinaryReader(stream);
        try
        {
            if (reader.ReadInt32() != 1) throw new InvalidDataException("Expected W3O version 1.");
            var bundle = new ObjectBundle();
            foreach (var kind in Order)
            {
                int present = reader.ReadInt32();
                if (present == 0) continue;
                if (present != 1) throw new InvalidDataException($"Invalid {kind} presence flag {present}.");
                bundle.Add(ObjectFile.ReadTable(kind, reader, data));
            }
            if (stream.Position != stream.Length) throw new InvalidDataException("Trailing W3O data.");
            return bundle;
        }
        catch (EndOfStreamException ex)
        {
            throw new InvalidDataException($"Truncated W3O header at {stream.Position}.", ex);
        }
    }

    public byte[] Write()
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(1);
        foreach (var kind in Order)
        {
            if (tables.TryGetValue(kind, out var table))
            {
                writer.Write(1);
                writer.Write(table.Write());
            }
            else writer.Write(0);
        }
        return stream.ToArray();
    }

    public static void Pack(string folder, string destination)
    {
        var bundle = new ObjectBundle();
        foreach (var kind in Order)
        {
            var path = Path.Combine(folder, ObjectFile.FileName(kind));
            if (File.Exists(path)) bundle.Add(ObjectFile.Read(kind, File.ReadAllBytes(path)));
        }
        if (bundle.Tables.Count == 0) throw new InvalidDataException("No war3map object tables found.");
        byte[] bytes = bundle.Write();
        using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write);
        output.Write(bytes);
    }

    public void Split(string destination)
    {
        var target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(destination));
        if (Directory.Exists(target) || File.Exists(target))
            throw new IOException($"Choose a new directory for the extracted tables: {target}");
        var staging = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        Directory.CreateDirectory(staging);
        try
        {
            foreach (var (kind, table) in tables)
                File.WriteAllBytes(Path.Combine(staging, ObjectFile.FileName(kind)), table.Write());
            Directory.Move(staging, target);
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        }
    }
}
