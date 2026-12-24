using JassSharp.Emit;
using JassSharp.Syntax;
using Xunit;

namespace JassSharp.Compiler.Tests;

public sealed class InlineArithmeticTests
{
    private static string Compile(string source, bool headless = true)
    {
        var unit = new Parser(new Lexer("namespace Inlining { " + source + " }").Lex()).ParseNamespace();
        Assert.DoesNotContain(Checker.Check(unit, implicitWarcraft3: !headless), d => d.Severity == "error");
        return new Codegen(headless).Emit(unit);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ExpandsNumericExpressionsWithoutLosingTheExport(bool headless)
    {
        string lua = Compile("""
            [Inline] int Square(int x) => x * x;
            [Inline] float ToMilliseconds(float seconds) => seconds * 1000.0;
            int Distance(int dx, int dy) => Square(dx) + Square(dy);
            float Delay() => ToMilliseconds(0.5);
            """, headless);
        Assert.Contains("function Square(x)", lua);
        Assert.Contains("return ((dx * dx) + (dy * dy))", lua);
        Assert.Contains("return (0.5 * 1000.0)", lua);
    }

    [Fact]
    public void KeepsCallsWhenSubstitutionCouldChangeBehavior()
    {
        string lua = Compile("""
            [Inline] int Square(int x) => x * x;
            [Inline] int First(int x, int y) => x;
            [Inline] [Trace] int Logged(int x) => x + 1;
            int Next() => 5;
            int Compute(int n) {
                Square(n);
                int a = Square(Next());
                int b = First(n, Next());
                return Logged(n);
            }
            """);
        Assert.Contains("Square(n)", lua);
        Assert.Contains("local a = Square(Next())", lua);
        Assert.Contains("local b = First(n, Next())", lua);
        Assert.Contains("return Logged(n)", lua);
    }

    [Fact]
    public void ResolvesMethodShadowingBeforeInlining()
    {
        string lua = Compile("""
            [Inline] int Square(int x) => x * x;
            class Sensor {
                int Square(int n) => n + 1;
                int Read(int n) => Square(n);
            }
            """);
        Assert.Contains("return self:Square(n)", lua);
    }
}
