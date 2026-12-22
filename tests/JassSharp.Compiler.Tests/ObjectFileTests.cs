using JassSharp.Objects;
using Xunit;

namespace JassSharp.Compiler.Tests;

public class ObjectFileTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void PreservesBothTablesAndSets(int version)
    {
        foreach (var kind in Enum.GetValues<ObjectKind>())
        {
            var file = new ObjectFile(kind, version);
            int level = file.HasLevels ? 2 : 0;
            file.Originals.Add(new("hfoo", ObjectFile.Zero, [new(0,
                [new("unam", FieldType.Text, "Страж", End: "hfoo")])]));
            var entry = new ObjectEntry("hfoo", "h001", [new(0,
                [new("uhpm", FieldType.Int, -42), new("umvs", FieldType.Real, 3.125f),
                 new("abcd", FieldType.Unreal, 0.5f, level, level)])]);
            if (version == 3) entry.Sets.Add(new(7, []));
            file.Customs.Add(entry);
            var bytes = file.Write();
            var decoded = ObjectFile.Read(kind, bytes);
            Assert.Equal(bytes, decoded.Write());
            Assert.Equal(-42, decoded.Customs.Single().Sets[0].Fields[0].Value);
            Assert.Throws<InvalidDataException>(() => ObjectFile.Read(kind, bytes[..^1]));
        }
    }

    [Fact]
    public void ReadsIndependentUnitFixture()
    {
        var bytes = Convert.FromHexString("02000000 00000000 01000000 68666F6F 68303031 01000000 7568706D 00000000 20030000 00000000".Replace(" ", ""));
        var file = ObjectFile.Read(ObjectKind.Unit, bytes);
        Assert.Equal("hfoo", file.Customs.Single().BaseId);
        Assert.Equal(800, file.Customs[0].Sets.Single().Fields.Single().Value);
        Assert.Equal(bytes, file.Write());
    }

    [Fact]
    public void RejectsUnsupportedOrLossyData()
    {
        Assert.Throws<InvalidDataException>(() => ObjectFile.Read(ObjectKind.Item, new byte[12]));
        Assert.Throws<InvalidDataException>(() => ObjectFile.Read(ObjectKind.Item, Convert.FromHexString("02000000FFFFFFFF00000000")));
        var file = new ObjectFile(ObjectKind.Item);
        file.Customs.Add(new("ratf", "I000", [new(0, [new("unam", FieldType.Text, "a\0b")])]));
        Assert.Throws<InvalidDataException>(() => file.Write());
    }
}
