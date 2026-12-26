using JassSharp.Emit;
using JassSharp.Syntax;
using Xunit;

namespace JassSharp.Compiler.Tests;

public sealed class ReadOnlyStructTests
{
    private static NsUnit Parse(string body) =>
        new Parser(new Lexer("namespace Demo { " + body + " }").Lex()).ParseNamespace();

    private static string Compile(string body, bool headless = true)
    {
        var unit = Parse(body);
        Assert.DoesNotContain(Checker.Check(unit, implicitWarcraft3: !headless, strictUnknownCalls: true),
            d => d.Severity == "error");
        return new Codegen(headless).Emit(unit);
    }

    private static string Body(string lua, string name) =>
        lua.Split("function " + name + "(")[1].Split("\nend")[0];

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ReplacesNonEscapingValuesWithComponentsInBothModes(bool headless)
    {
        var lua = Compile("""
            readonly struct Point(float X, float Y);
            float Distance(float x, float y) {
                var p = new Point(x, y);
                return p.X * p.X + p.Y * p.Y;
            }
            Point Save(float x, float y) {
                var p = new Point(x, y);
                return p;
            }
            """, headless);
        string distance = Body(lua, "Distance");
        Assert.Contains("__jasssharp_component_", distance);
        Assert.DoesNotContain(".new(", distance);
        Assert.DoesNotContain("{", distance);
        Assert.DoesNotContain("p.", distance);
        Assert.Contains(".new(x, y)", Body(lua, "Save"));
    }

    [Fact]
    public void EqualityUsesStoredFieldsAndIgnoresComputedGetters()
    {
        var lua = Compile("""
            readonly struct Point(int X, int Y) {
                public int Sum => X + Y;
            }
            bool Equal(Point a, Point b) => a == b;
            bool Different(Point a, Point b) => a != b;
            """);
        string eq = Body(lua, "Point.__eq");
        Assert.Contains("getmetatable(a) == getmetatable(b)", eq);
        Assert.Contains("a.X == b.X", eq);
        Assert.Contains("a.Y == b.Y", eq);
        Assert.DoesNotContain(".Sum", eq);
        Assert.Contains("a ~= b", Body(lua, "Different"));
    }

    [Fact]
    public void ExplicitConstructorsRespectParameterOrderAndSideEffects()
    {
        var lua = Compile("""
            readonly struct Position {
                public int X;
                public int Y { get; }
                public Position(int y, int x) { X = x; this.Y = y; }
            }
            int Read(Func<int> next) {
                var p = new Position(next(), next());
                return p.X + p.X;
            }
            """);
        var read = Body(lua, "Read");
        Assert.Contains(" = next(), next()", read);
        Assert.Contains("__jasssharp_component_1_1 + __jasssharp_component_1_1", read);
        Assert.DoesNotContain(".new(", read);
    }

    [Fact]
    public void KeepsConstructionWhenAValueEscapesOrTheConstructorComputes()
    {
        var lua = Compile("""
            readonly struct P(int X);
            readonly struct Magnitude {
                public int N;
                public Magnitude(int n) { N = n * n; }
            }
            int Inspect(P p) => p.X;
            int Pass(int x) { var p = new P(x); return Inspect(p); }
            int Compute(int x) { var m = new Magnitude(x); return m.N; }
            int Replace(int x) { var p = new P(x); p = new P(5); return p.X; }
            int Capture(int x) { var p = new P(x); Func<int> read = () => p.X; return read(); }
            """);
        foreach (var name in new[] { "Pass", "Compute", "Replace", "Capture" })
            Assert.Contains(".new(x)", Body(lua, name));
    }

    [Fact]
    public void StructsImplementReadOnlyContractsAndWorkWithExtensions()
    {
        var lua = Compile("""
            interface IPosition { int X { get; } }
            readonly struct Position(int X) : IPosition;
            class Ops { static int Twice(this Position p) => p.X * 2; }
            int Read(IPosition p) => p.X;
            int Run(Position p) => p.Twice() + Read(p);
            """);
        Assert.Contains(".Twice(p)", lua);
    }

    [Fact]
    public void NullChoosesOnlyTheReferenceOverload()
    {
        Compile("""
            readonly struct P(int X);
            class Ops {
                public static int Read(P value) => value.X;
                public static int Read(string value) => 0;
            }
            int Run() => Ops.Read(null);
            """);
    }

    [Theory]
    [InlineData("void Set(P p) { p.X = 9; }", "только для чтения")]
    [InlineData("void Set(P p) { p.X++; }", "только для чтения")]
    [InlineData("void Set(List<P> points) { points[0].X += 1; }", "только для чтения")]
    [InlineData("readonly struct Q { int X; void Set() { X = 9; } }", "только для чтения")]
    [InlineData("readonly struct Q { int X; Q(Q other) { other.X = 2; } }", "только для чтения")]
    [InlineData("readonly struct Q { int X { get; private set; } }", "set")]
    [InlineData("readonly struct Q { event Action Changed; }", "событие")]
    [InlineData("class Bad : P {}", "наследовать")]
    [InlineData("class Base {} readonly struct Derived : Base {}", "интерфейсы")]
    [InlineData("bool F(P p) => p == null;", "одинаковых типов")]
    [InlineData("P F() => null;", "null")]
    [InlineData("void F() { P p; }", "инициализатор")]
    [InlineData("void F() { var map = new Dictionary<P, int>(); }", "ключ Dictionary")]
    public void RejectsInvalidUses(string source, string fragment)
    {
        var unit = Parse("readonly struct P(int X); " + source);
        Assert.Contains(Checker.Check(unit, implicitWarcraft3: false),
            d => d.Severity == "error" && d.Message.Contains(fragment));
    }
}
