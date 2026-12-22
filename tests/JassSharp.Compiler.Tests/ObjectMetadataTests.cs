using JassSharp.Objects;
using JassSharp.Syntax;
using Xunit;

namespace JassSharp.Compiler.Tests;

public class ObjectMetadataTests
{
    private const string Sheet = """
        ID;PWXL;N;E
        B;X8;Y500000
        C;X1;Y1;K"ID"
        C;X2;K"type"
        C;X3;K"data"
        C;X4;K"repeat"
        C;X5;K"useSpecific"
        C;X6;K"notSpecific"
        C;X7;K"field"
        F;P0;X1;Y2
        C;K"Hbz2"
        C;X2;K"unreal"
        C;X3;K2
        C;X4;K4
        C;X5;K"AHbz, ACbz"
        C;X6;K"ACbz"
        C;X7;K"Data;; value"
        C;X1;Y4;K"alev"
        C;X2;K"int"
        C;X3;K0
        C;X4;K0
        C;X1;Y5;K"acdn"
        C;X2;K"unreal"
        C;X3;K0
        C;X4;K4
        E
        """;

    private static ObjectDefinition Parse(string field, string prototype = "AHbz")
    {
        var metadata = new ObjectMetadata();
        metadata.Add(ObjectKind.Ability, "\uFEFF" + Sheet.ReplaceLineEndings("\r\n"));
        List<ObjectDefinition> definitions = [];
        ObjectDeclarations.Parse("namespace Test { using Warcraft3.ObjectData; const int Spell = " +
            $"ObjectData.Ability('{prototype}', 'A001', {field}); }}", definitions, metadata);
        return definitions.Single();
    }

    [Fact]
    public void FieldHintsUseValidationRulesAndDecodeEscapedSeparators()
    {
        var metadata = new ObjectMetadata();
        metadata.Add(ObjectKind.Ability, Sheet);
        Assert.Empty(metadata.Fields(ObjectKind.Unit, "hfoo"));
        var allowed = metadata.Fields(ObjectKind.Ability, "AHbz").ToArray();
        Assert.Equal(new ObjectMetadata.FieldHint("Hbz2", "Data; value", "Unreal", true, 2), allowed[0]);
        Assert.Equal(new[] { "acdn", "alev" },
            metadata.Fields(ObjectKind.Ability, "ACbz").Select(field => field.Id));
        Assert.False(allowed.Single(field => field.Id == "alev").Leveled);
    }

    [Fact]
    public void ReadsSparseCoordinatesAndUsesPrototypeInsteadOfCustomId()
    {
        var obj = Parse("Levels(6), Unreal('Hbz2', 75, 6, 2), Cooldown(1.5, 6)");
        Assert.Equal(3, obj.Fields.Count);
        Assert.Equal(new ObjectField("Hbz2", FieldType.Unreal, 75f, 6, 2), obj.Fields[1]);
        Assert.Equal(new ObjectField("acdn", FieldType.Unreal, 1.5f, 6), obj.Fields[2]);
    }

    [Theory]
    [InlineData("Real('acdn', 1.5, 2)", "AHbz", "expects Unreal")]
    [InlineData("Int('xxxx', 5)", "AHbz", "missing")]
    [InlineData("Unreal('Hbz2', 1.0, 1, 1)", "AHbz", "column 2")]
    [InlineData("Unreal('Hbz2', 1.0, 1, 2)", "ACbz", "not applicable")]
    [InlineData("Unreal('Hbz2', 1.0, 1, 2)", "AEbl", "not applicable")]
    [InlineData("Int('alev', 1, 1)", "AHbz", "level 0")]
    [InlineData("Unreal('acdn', 1.0)", "AHbz", "positive level")]
    [InlineData("Cooldown(1.0, 0)", "AHbz", "positive ability level")]
    [InlineData("Levels(2), Int('alev', 3)", "AHbz", "Duplicate field")]
    public void RejectsInvalidFieldAtSource(string initializer, string prototype, string expected)
    {
        var error = Assert.Throws<ParseException>(() => Parse(initializer, prototype));
        Assert.Contains(expected, error.Message);
        Assert.True(error.Col > 1);
    }

    [Theory]
    [InlineData("X0", "invalid coordinate")]
    [InlineData("K1", "duplicate cell")]
    [InlineData("X1;Y6;K\"unterminated", "unclosed string")]
    public void RejectsMalformedMetadata(string record, string expected)
    {
        var error = Assert.Throws<InvalidDataException>(() =>
            new ObjectMetadata().Add(ObjectKind.Ability, Sheet[..^1] + "C;" + record + "\nE"));
        Assert.Contains(expected, error.Message);
    }

    [Fact]
    public void SharedUnitSheetDistinguishesItemOnlyAndHeroOnlyFields()
    {
        const string shared = """
            ID;PWXL;N;E
            C;X1;K"ID"
            C;X2;K"type"
            C;X3;K"useItem"
            C;X4;K"useUnit"
            C;X5;K"useHero"
            C;X1;Y2;K"item"
            C;X2;K"string"
            C;X3;K1
            C;X4;K0
            C;X5;K0
            C;X1;Y3;K"hero"
            C;X2;K"string"
            C;X3;K0
            C;X4;K0
            C;X5;K1
            E
            """;
        var metadata = new ObjectMetadata();
        metadata.Add(ObjectKind.Unit, shared);
        metadata.Add(ObjectKind.Item, shared);
        var item = new ObjectField("item", FieldType.Text, "Relic");
        var hero = new ObjectField("hero", FieldType.Text, "Paladin");
        Assert.Null(metadata.ErrorFor(ObjectKind.Item, "ratf", item));
        Assert.NotNull(metadata.ErrorFor(ObjectKind.Unit, "Hpal", item));
        Assert.Null(metadata.ErrorFor(ObjectKind.Unit, "Hpal", hero));
        Assert.NotNull(metadata.ErrorFor(ObjectKind.Item, "ratf", hero));
        Assert.Null(metadata.ErrorFor(ObjectKind.Buff, "BHbz", hero));
    }

    [Fact]
    public void TypedFieldsSurviveBinaryRoundTripWithoutMetadata()
    {
        List<ObjectDefinition> declarations = [];
        ObjectDeclarations.Parse("""
            namespace Test {
                using Warcraft3.ObjectData;
                const int Guard = ObjectData.Unit('hfoo', 'h001', Mana(80), GoldCost(150), LumberCost(20));
                const int Spell = ObjectData.Ability('AHbz', 'A001', ManaCost(40, 1), CastRange(700, 1), Duration(2.5, 1));
            }
            """, declarations);
        var units = new ObjectFile(ObjectKind.Unit);
        var spells = new ObjectFile(ObjectKind.Ability);
        ObjectDeclarations.Merge(units, [declarations[0]]);
        ObjectDeclarations.Merge(spells, [declarations[1]]);
        var costs = ObjectFile.Read(units.Kind, units.Write()).Customs.Single().Sets.Single().Fields;
        var effects = ObjectFile.Read(spells.Kind, spells.Write()).Customs.Single().Sets.Single().Fields;
        Assert.Equal(new[] { "umpm", "ugol", "ulum" }, costs.Select(f => f.Id));
        Assert.Equal(new[] { "amcs", "aran", "adur" }, effects.Select(f => f.Id));
        Assert.All(effects, f => Assert.Equal(1, f.Level));
        Assert.Equal(FieldType.Int, effects[0].Type);
        Assert.Equal(FieldType.Unreal, effects[1].Type);
        Assert.Equal(2.5f, effects[2].Value);
    }
}
