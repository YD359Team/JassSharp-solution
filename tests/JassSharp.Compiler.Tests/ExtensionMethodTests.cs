using JassSharp.Emit;
using JassSharp.Syntax;
using Xunit;

namespace JassSharp.Compiler.Tests;

public sealed class ExtensionMethodTests
{
    private static NsUnit Parse(string text) => new Parser(new Lexer(text).Lex()).ParseNamespace();

    private static string Compile(string body, bool wc3 = false, params NsUnit[] imports)
    {
        var unit = Parse("namespace Demo { " + body + " }");
        Assert.DoesNotContain(Checker.Check(unit, imports: imports, implicitWarcraft3: wc3, strictUnknownCalls: true),
            d => d.Severity == "error");
        return new Codegen(!wc3).Emit(unit, imports);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EmitsDirectStaticCallsAndEvaluatesTheReceiverOnce(bool wc3)
    {
        string lua = Compile("""
            class Ext {
                public static int Times(this int value, int n) => value * n;
            }
            int Next() => 5;
            int Scale() { var n = Next().Times(2); return n.Times(3); }
            int Direct() => Ext.Times(4, 5);
            """, wc3);
        Assert.Contains("local n = __jasssharp_type_4_Demo_3_Ext.Times(Next(), 2)", lua);
        Assert.Contains("return __jasssharp_type_4_Demo_3_Ext.Times(n, 3)", lua);
        Assert.Contains(".Times(4, 5)", lua);
        Assert.DoesNotContain(":Times(", lua);
        Assert.DoesNotContain("type(", lua);
    }

    [Fact]
    public void UsesOverloadsInheritedReceiversAndOrdinaryMethodsFirst()
    {
        var lua = Compile("""
            class Base { int Value() => 9; }
            class Child : Base {}
            class Ext {
                static int Value(this Base value) => 0;
                static int Read(this Base value) => value.Value();
                static string Read(this string text) => text;
                static float Score(this float value) => value;
                static int Score(this int value) => value;
            }
            int A(Child c) => c.Value();
            int B(Child c) => c.Read();
            string C(string s) => s.Read();
            int D(int n) => n.Score();
            """);
        Assert.Contains("return c:Value()", lua);
        Assert.Contains(".Read(c)", lua);
        Assert.Contains(".__jasssharp_overload_1_Read(s)", lua);
        Assert.Contains(".__jasssharp_overload_1_Score(n)", lua);
    }

    [Fact]
    public void RequiresDirectImportsAndReportsAmbiguousCandidates()
    {
        var first = Parse("namespace A { class One { static int Cost(this int x) => x; } }");
        var second = Parse("namespace B { class Two { static int Cost(this int x) => x; } }");
        var lua = Compile("using A; int F() => 5.Cost();", false, first, second);
        Assert.Contains("__jasssharp_type_1_A_3_One.Cost(5)", lua);
        var missing = Parse("namespace Demo { int F() => 5.Cost(); }");
        Assert.Contains(Checker.Check(missing, imports: [first], strictUnknownCalls: true),
            d => d.Severity == "error" && d.Message.Contains("Cost"));
        var ambiguous = Parse("namespace Demo { using A; using B; int F() => 5.Cost(); }");
        Assert.Contains(Checker.Check(ambiguous, imports: [first, second]),
            d => d.Severity == "error" && d.Message.Contains("неоднозначная"));
    }

    [Fact]
    public void FoldsImportedExtensionsAtNamespaceLocalAndCallSites()
    {
        var ext = Parse("namespace Units { class Time { static constexpr int Ticks(this int s) => s * 32; } }");
        var lua = Compile("""
            using Units;
            constexpr int Delay = 3.Ticks();
            int A() => Delay;
            int B() { constexpr var n = 2.Ticks(); return n; }
            int C() => 1.Ticks().Ticks();
            int D(int n) => n.Ticks();
            """, false, ext);
        Assert.Contains("return 96", lua);
        Assert.Contains("return 64", lua);
        Assert.Contains("return 1024", lua);
        Assert.Contains(".Ticks(n)", lua);
    }

    [Fact]
    public void SupportsCollectionAndWarcraftReceivers()
    {
        var lua = Compile("""
            using Warcraft3;
            class Ext {
                static int Size(this List<int> values) => values.Count;
                static bool IsWounded(this unit target) => GetWidgetLife(target) < 10.0;
            }
            int Count(List<int> items) => items.Size();
            bool Injured(unit u) => u.IsWounded();
            """, true);
        Assert.Contains(".Size(items)", lua);
        Assert.Contains(".IsWounded(u)", lua);
    }

    [Theory]
    [InlineData("int F(this int x) => x;")]
    [InlineData("class Bad { int F(this int x) => x; }")]
    [InlineData("class Bad { static int F(int x, this int y) => x; }")]
    [InlineData("class Bad { static int F(this int x, this int y) => x; }")]
    public void RejectsMisplacedReceiver(string declaration)
    {
        Assert.Contains("this", Assert.Throws<ParseException>(() => Parse("namespace Demo { " + declaration + " }")).Message);
    }

    [Theory]
    [InlineData("int F() => 1.Apply(true);")]
    [InlineData("int F() => 1.Apply();")]
    [InlineData("bool F() => 1.Apply(2);")]
    public void ChecksArgumentAndResultTypes(string use)
    {
        var unit = Parse("namespace Demo { class Ext { static int Apply(this int n, int x) => x; } " + use + " }");
        Assert.Contains(Checker.Check(unit, implicitWarcraft3: false), d => d.Severity == "error");
    }
}
