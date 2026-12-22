using JassSharp.Objects;
using JassSharp.Syntax;
using Xunit;

namespace JassSharp.Compiler.Tests;

public class ObjectDeclarationTests
{
    private static string Source(string expr) =>
        "namespace Creatures { using Warcraft3.ObjectData; const int Guard = " + expr + "; }";

    [Fact]
    public void CompilesConstAndMergesDefaultFieldsWithoutLosingOverrides()
    {
        List<ObjectDefinition> definitions = [];
        var unit = ObjectDeclarations.Parse(Source("ObjectData.Unit('hfoo','h001', Health(850), Name(\"Страж\"))"), definitions);
        Assert.Equal("h001", Assert.IsType<RawExpr>(unit.Consts.Single().Value).Id);
        var file = new ObjectFile(ObjectKind.Unit, 3);
        file.Customs.Add(new("hfoo", "h001", [
            new(0, [new("uhpm", FieldType.Int, 500, End: "hfoo"), new("ugol", FieldType.Int, 5)]),
            new(2, [new("uhpm", FieldType.Int, 750)])]));
        ObjectDeclarations.Merge(file, definitions);
        ObjectDeclarations.Merge(file, definitions);
        var sets = ObjectFile.Read(ObjectKind.Unit, file.Write()).Customs.Single().Sets;
        Assert.Equal(3, sets[0].Fields.Count);
        Assert.Equal(850, sets[0].Fields[0].Value);
        Assert.Equal("hfoo", sets[0].Fields[0].End);
        Assert.Equal(5, sets[0].Fields[1].Value);
        Assert.Equal("Страж", sets[0].Fields[2].Value);
        Assert.Equal(750, sets[1].Fields.Single().Value);
    }

    [Fact]
    public void UpdatesOriginalAndPreservesLevelAndColumn()
    {
        List<ObjectDefinition> definitions = [];
        ObjectDeclarations.Parse(Source("ObjectData.Ability('AHbz','AHbz', Real('Hbz2', -2.5, 3, 2))"), definitions);
        var file = new ObjectFile(ObjectKind.Ability);
        ObjectDeclarations.Merge(file, definitions);
        var original = ObjectFile.Read(file.Kind, file.Write()).Originals.Single();
        Assert.Equal(ObjectFile.Zero, original.CustomId);
        Assert.Equal(new ObjectField("Hbz2", FieldType.Real, -2.5f, 3, 2, "AHbz"), original.Sets.Single().Fields.Single());
    }

    [Fact]
    public void CatalogUsesStableNamesAndEscapesUnsafeRawcodes()
    {
        var file = new ObjectFile(ObjectKind.Ability);
        file.Originals.Add(new("AHbz", ObjectFile.Zero, [new(0, [])]));
        file.Customs.Add(new("AHbz", "A001", [new(0, [])]));
        file.Customs.Add(new("AHbz", "A'01", [new(0, [])]));
        var ns = ObjectDeclarations.Parse(ObjectCatalog.Generate(file));
        Assert.Equal("MapAbilities", ns.Name);
        Assert.Equal(new[] { "Hex_41273031", "Id_A001", "Id_AHbz" }, ns.Consts.Select(c => c.Name));
    }

    [Theory]
    [InlineData("ObjectData.Unit('abc','h001')")]
    [InlineData("ObjectData.Unit('hfoo','h001', Health(1), Int('uhpm',2))")]
    [InlineData("ObjectData.Unit('hfoo','h001', Health(2.5))")]
    [InlineData("ObjectData.Unit('hfoo','h001', Health(GetValue()))")]
    [InlineData("ObjectData.Item('ratf','I001', Int('ugol', 3, 1))")]
    [InlineData("ObjectData.Buff('BHbz','B001', Text('fnam', 1))")]
    public void RejectsInvalidInitializers(string expr) =>
        Assert.Throws<ParseException>(() => ObjectDeclarations.Parse(Source(expr)));

    [Fact]
    public void RejectsDuplicateIdsAcrossModulesAndConflictingBases()
    {
        List<ObjectDefinition> definitions = [];
        ObjectDeclarations.Parse(Source("ObjectData.Item('ratf','I001')"), definitions);
        var file = new ObjectFile(ObjectKind.Item);
        file.Customs.Add(new("ratc", "I001", [new(0, [])]));
        Assert.Throws<InvalidDataException>(() => ObjectDeclarations.Merge(file, definitions));
        Assert.Throws<InvalidDataException>(() => ObjectDeclarations.Group(definitions.Concat(definitions)));
    }
}
