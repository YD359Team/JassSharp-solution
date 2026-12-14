using Xunit;
using JassSharp;
using JassSharp.Emit;
using JassSharp.Runtime;
using JassSharp.Syntax;

namespace JassSharp.Compiler.Tests;

public sealed class FourCCCodegenTests
{
    [Theory]
    [InlineData("hfoo", 1751543663)]
    [InlineData("Hpal", 1215324524)]
    public void LiteralFourCC_IsEmittedAsIntegerConstant(string rawcode, int expected)
    {
        var unit = Parse($$"""
            namespace FourCCTests
            {
                using Warcraft3;

                public void OnInit()
                {
                    int id = FourCC("{{rawcode}}");
                }
            }
            """);

        var errors = Checker.Check(unit).Where(d => d.Severity == "error").ToArray();
        Assert.Empty(errors);

        var lua = new Codegen().Emit(unit);

        Assert.Contains(expected.ToString(System.Globalization.CultureInfo.InvariantCulture), lua);
        Assert.DoesNotContain($"FourCC(\"{rawcode}\")", lua);
    }

    [Fact]
    public void ImportedRawcodeConstant_IsFoldedAtUseSite()
    {
        var catalog = Parse("""
            namespace Warcraft3.Units
            {
                const int Footman = 'hfoo';
            }
            """);
        var unit = Parse("""
            namespace RawcodeCatalogTests
            {
                using Warcraft3.Units;

                public void OnInit()
                {
                    int unitType = Warcraft3.Units.Footman;
                }
            }
            """);

        var errors = Checker.Check(unit, imports: [catalog])
            .Where(diagnostic => diagnostic.Severity == "error")
            .ToArray();
        Assert.Empty(errors);

        var lua = new Codegen().Emit(unit, [catalog]);

        Assert.Contains("1751543663", lua);
        Assert.DoesNotContain("Warcraft3_Units_Footman", lua);
    }

    [Fact]
    public void DynamicFourCC_RemainsRuntimeCall()
    {
        var unit = Parse("""
            namespace FourCCTests
            {
                using Warcraft3;

                public void OnInit()
                {
                    string rawcode = "hfoo";
                    int id = FourCC(rawcode);
                }
            }
            """);

        var errors = Checker.Check(unit).Where(d => d.Severity == "error").ToArray();
        Assert.Empty(errors);

        var lua = new Codegen().Emit(unit);

        Assert.Contains("FourCC(rawcode)", lua);
    }

    [Fact]
    public void RawcodeLiteral_StillEmitsIntegerConstant()
    {
        var unit = Parse("""
            namespace FourCCTests
            {
                public void OnInit()
                {
                    int id = 'hfoo';
                }
            }
            """);

        var lua = new Codegen().Emit(unit);

        Assert.Contains("1751543663", lua);
    }

    [Fact]
    public void RawcodePack_UsesBigEndianFourCharacterEncoding()
    {
        Assert.Equal(1751543663, Rawcode.Pack("hfoo"));
        Assert.Equal(1215324524, Rawcode.Pack("Hpal"));
    }

    private static NsUnit Parse(string source) =>
        new Parser(new Lexer(source).Lex()).ParseNamespace();
}
