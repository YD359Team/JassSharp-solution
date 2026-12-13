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
    [InlineData("Hpal", 1215326572)]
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
        Assert.Equal(1215326572, Rawcode.Pack("Hpal"));
    }

    private static NsUnit Parse(string source) =>
        new Parser(new Lexer(source).Lex()).ParseNamespace();
}
