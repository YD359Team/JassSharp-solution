using JassSharp.Emit;
using JassSharp.Syntax;
using Xunit;

namespace JassSharp.Compiler.Tests;

public sealed class ConstexprTests
{
    private static NsUnit Parse(string text) => new Parser(new Lexer(text).Lex()).ParseNamespace();

    private static string Compile(string body, bool headless = true, NsUnit[]? imports = null)
    {
        var unit = Parse("namespace Demo { " + body + " }");
        Assert.DoesNotContain(Checker.Check(unit, imports: imports, implicitWarcraft3: !headless),
            d => d.Severity == "error");
        return new Codegen(headless).Emit(unit, imports);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FoldsNestedCallsAndForwardReferencesButKeepsDynamicCalls(bool headless)
    {
        var lua = Compile("""
            constexpr int Limit = Twice(Twice(Base));
            constexpr int Base = 8;
            constexpr int Twice(int n) => n * 2;
            int Dynamic(int value) => Twice(value);
            int Static() => Twice(Limit);
            int Local() { constexpr var n = Limit + 1; return Twice(n); }
            """, headless);
        Assert.Contains("return Twice(value)", lua);
        Assert.Contains("return 64", lua);
        Assert.Contains("return 66", lua);
        Assert.DoesNotContain("local Limit", lua);
        Assert.DoesNotContain("local n =", lua);
    }

    [Fact]
    public void ConstantArgumentsUseTheDeclaringNamespaceAndRespectShadowing()
    {
        var math = Parse("namespace Scale { constexpr int Rate = 4; constexpr int Boost(int n) => n * Rate; }");
        var lua = Compile("""
            using Scale;
            constexpr int Rate = 7;
            int A() => Scale.Boost(Rate);
            int B(int Rate) => Boost(Rate);
            int C() => Scale.Rate;
            """, imports: [math]);
        Assert.Contains("return 28", lua);
        Assert.Contains("return Boost(Rate)", lua);
        Assert.Contains("return 4", lua);
    }

    [Fact]
    public void FoldsStaticMethodsAndPreservesImplicitEnumNumbering()
    {
        var lua = Compile("""
            class Bits {
                public static constexpr int Flag(int index) => 1 << index;
            }
            constexpr int Initial = Bits.Flag(3);
            enum Id { Start = Initial, Next, Other = Bits.Flag(5), Last }
            int Mask() => Bits.Flag(1);
            int Variable(int i) => Bits.Flag(i);
            """);
        Assert.Contains("Id_Start = 8", lua);
        Assert.Contains("Id_Next = 9", lua);
        Assert.Contains("Id_Other = 32", lua);
        Assert.Contains("Id_Last = 33", lua);
        Assert.Contains("return 2", lua);
        Assert.Contains(".Flag(i)", lua);
    }

    [Fact]
    public void UsesLuaModuloShortCircuitAndInvariantLiterals()
    {
        var lua = Compile("""
            constexpr int Remainder = -7 % 4;
            constexpr bool Safe = false && (1 / 0 == 0);
            constexpr float Seconds = 125.0 / 1000.0;
            constexpr string Tag = "fire" + ".dot";
            constexpr int Packed = 'hfoo';
            int A() => Remainder;
            bool B() => Safe;
            float C() => Seconds;
            string D() => Tag;
            int E() => Packed;
            """);
        Assert.Contains("return 1", lua);
        Assert.Contains("return false", lua);
        Assert.Contains("return 0.125", lua);
        Assert.Contains("return \"fire.dot\"", lua);
        Assert.Contains("return 1751543663", lua);
    }

    [Fact]
    public void LocalsDoNotLeakAndInlineCanUseAnErasedLocal()
    {
        var lua = Compile("""
            constexpr int Size = 3;
            [Inline] int Twice(int n) => n * 2;
            int A() { constexpr int Size = 9; return Twice(Size); }
            int B() => Size;
            int C(int Size) => Size;
            """);
        Assert.Contains("return (9 * 2)", lua);
        Assert.Contains("return 3", lua);
        Assert.Contains("return Size", lua);
    }

    [Theory]
    [InlineData("int Next() => 5; constexpr int N = Next();", "выполнения")]
    [InlineData("constexpr int A = B; constexpr int B = A;", "цикл")]
    [InlineData("constexpr int F(int n) => F(n);", "цикл")]
    [InlineData("int state; constexpr int F() => state;", "неизвестно")]
    [InlineData("constexpr int F(int n) { n++; return n; }", "return")]
    [InlineData("constexpr int N = 1 / 0;", "ноль")]
    [InlineData("constexpr int N = 1 / 2;", "дробного")]
    [InlineData("constexpr int N = 2147483647 + 1;", "переполнение")]
    [InlineData("constexpr int N = 0; void Run() { N = 1; }", "запрещено")]
    [InlineData("void Run() { constexpr int n = 1; n++; }", "запрещено")]
    [InlineData("void Run(int arg) { constexpr int n = arg; }", "неизвестно")]
    [InlineData("constexpr int F(int n) => n; hook int F(int n) => n;", "перехватывать")]
    public void RejectsImpureOrInvalidConstantCode(string body, string expected)
    {
        var unit = Parse("namespace Demo { " + body + " }");
        Assert.Contains(Checker.Check(unit, implicitWarcraft3: false),
            d => d.Severity == "error" && d.Message.Contains("constexpr") && d.Message.Contains(expected));
    }
}
