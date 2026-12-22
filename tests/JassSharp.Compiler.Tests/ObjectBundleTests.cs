using JassSharp.Objects;
using Xunit;

namespace JassSharp.Compiler.Tests;

public class ObjectBundleTests
{
    [Fact]
    public void ReadsIndependentW3OWithOnlyAnAbilityTable()
    {
        // Four absent tables, one present v2 ability table, two absent tables.
        var bytes = Convert.FromHexString("01000000" + new string('0', 32) + "0100000002000000" + new string('0', 32));
        var bundle = ObjectBundle.Read(bytes);
        Assert.Equal(ObjectKind.Ability, bundle.Tables.Single().Key);
        Assert.Equal(bytes, bundle.Write());
        Assert.Throws<InvalidDataException>(() => ObjectBundle.Read(bytes[..^1]));
        Assert.Throws<InvalidDataException>(() => ObjectBundle.Read([.. bytes, 0]));
        bytes[4] = 2;
        Assert.Throws<InvalidDataException>(() => ObjectBundle.Read(bytes));
    }

    [Fact]
    public void PreservesAllKindsVersionsAndTextBoundaries()
    {
        ObjectBundle bundle = new();
        foreach (var kind in Enum.GetValues<ObjectKind>())
        {
            var file = new ObjectFile(kind, 1 + (int)kind % 3);
            file.Customs.Add(new("hfoo", "h001", [new(0, [new("unam", FieldType.Text, kind.ToString())])]));
            bundle.Add(file);
        }
        var copy = ObjectBundle.Read(bundle.Write());
        Assert.Equal(7, copy.Tables.Count);
        foreach (var (kind, table) in bundle.Tables)
            Assert.Equal(table.Write(), copy.Tables[kind].Write());
    }

    [Fact]
    public void ResolvesPaddedAndMultilineStringsWithoutChangingIds()
    {
        var strings = MapStrings.Parse("\uFEFFSTRING 03\r\n// hint\r\n{\r\nСтраж\r\n// text\r\n}\r\n");
        Assert.Equal("Страж\n// text", strings.Resolve("TRIGSTR_3"));
        Assert.Equal("TRIGSTR_7", strings.Resolve("TRIGSTR_7"));
        var file = new ObjectFile(ObjectKind.Unit);
        file.Customs.Add(new("hfoo", "h001", [new(0, [new("unam", FieldType.Text, "TRIGSTR_003")])]));
        var code = ObjectCatalog.Generate(file, strings);
        Assert.Contains("// Страж // text", code);
        Assert.Equal("Id_h001", ObjectDeclarations.Parse(code).Consts.Single().Name);
    }

    [Theory]
    [InlineData("STRING 1\n{\nunterminated")]
    [InlineData("STRING 1\n{\n}\nSTRING 01\n{\n}")]
    [InlineData("STRING 2\nmissing-brace")]
    public void ReportsMalformedStringTables(string text) =>
        Assert.Throws<InvalidDataException>(() => MapStrings.Parse(text));
}
