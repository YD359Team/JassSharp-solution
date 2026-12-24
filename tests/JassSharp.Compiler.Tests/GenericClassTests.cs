using JassSharp.Emit;
using JassSharp.Syntax;
using Xunit;

namespace JassSharp.Compiler.Tests;

public sealed class GenericClassTests
{
    private const string Box = """
        class Box<T> {
            public event Action<T> Changed;
            public T Value { get; private set; }
            public Box(T initial) { Value = initial; }
            public void Set(T next) { Value = next; Changed(next); }
            public T Read() => Value;
            public void Visit(Action<T> visit) { visit(Value); }
        }
        """;

    private static NsUnit Parse(string code) => new Parser(new Lexer(code).Lex()).ParseNamespace();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ReusesOneLuaClassAndBindsEachUseIndependently(bool headless)
    {
        var unit = Parse("namespace Demo { " + Box + """
            void Run() {
                var number = new Box<int>(7);
                Box<string> text = new Box<string>("test");
                number.Changed += n => { int twice = n * 2; };
                text.Visit(s => { string label = s; });
                number.Set(9);
                string name = text.Read();
                int result = number.Value;
            }
            }
            """);
        Assert.DoesNotContain(Checker.Check(unit, implicitWarcraft3: !headless, strictUnknownCalls: true), d => d.Severity == "error");
        var lua = new Codegen(headless).Emit(unit);
        Assert.Single(lua.Split('\n'), line => line.StartsWith("function Box.new("));
        Assert.Contains("number:Set(9)", lua);
        Assert.DoesNotContain("Box<", lua);
    }

    [Theory]
    [InlineData("Box raw;")]
    [InlineData("Box<int, bool> wrong;")]
    [InlineData("var b = new Box<int>();")]
    [InlineData("var b = new Box<int>(true);")]
    [InlineData("var b = new Box<int>(1); b.Set(false);")]
    [InlineData("var b = new Box<int>(1); b.Value = 2;")]
    [InlineData("var b = new Box<int>(1); bool wrong = b.Read();")]
    [InlineData("var b = new Box<int>(1); b.Visit(n => { bool wrong = n; });")]
    [InlineData("var b = new Box<int>(1); b.Changed += n => { bool wrong = n; };")]
    [InlineData("Box<float> b = new Box<int>(1);")]
    [InlineData("T outside;")]
    [InlineData("Box<Missing> unknown;")]
    [InlineData("new Unknown<int>();")]
    public void RejectsInvalidConstructionsAndUses(string statement)
    {
        var unit = Parse("namespace Demo { " + Box + " void Run() { " + statement + " } }");
        Assert.Contains(Checker.Check(unit, implicitWarcraft3: false), d => d.Severity == "error");
    }

    [Fact]
    public void ResolvesNestedImportsArrayTypesAndCallbacks()
    {
        var lib = Parse("namespace Lib { " + Box + " }");
        var app = Parse("""
            namespace App {
                using Lib;
                class Packet { int Id; }
                class Pair<A, B> { public A First; public B Second; }
                void Run(Lib.Box<Pair<Packet, int[]>> data) {
                    int id = data.Read().First.Id;
                    int[] values = data.Value.Second;
                    data.Visit(pair => { Packet p = pair.First; });
                }
            }
            """);
        Assert.DoesNotContain(Checker.Check(app, imports: [lib], implicitWarcraft3: false, strictUnknownCalls: true),
            d => d.Severity == "error");
    }

    [Theory]
    [InlineData("class Factory<T> { T Make() => new T(); }", "Func<T>")]
    [InlineData("class Factory<T> { void Run(T item) { item.Unknown(); } }", "Unknown")]
    [InlineData("class Factory<T> { int Run(T item) => item.Id; }", "Id")]
    [InlineData("class Pair<A,B> { } void Run(Pair<int> pair) { }", "ожидает 2")]
    public void ReportsGenericDiagnostics(string code, string fragment)
    {
        var unit = Parse("namespace Demo { " + code + " }");
        Assert.Contains(Checker.Check(unit, implicitWarcraft3: false),
            d => d.Severity == "error" && d.Message.Contains(fragment));
    }

    [Fact]
    public void TypeArgumentsRespectWarcraftVisibility()
    {
        var unit = Parse("namespace Demo { " + Box + " void Run(Box<unit> target) { } }");
        Assert.Contains(Checker.Check(unit, implicitWarcraft3: false), d => d.Severity == "error");
        Assert.DoesNotContain(Checker.Check(unit, implicitWarcraft3: true), d => d.Severity == "error");
    }

    [Fact]
    public void RejectsDuplicateParameters() =>
        Assert.Throws<ParseException>(() => Parse("namespace Test { class Pair<T, T> { } }"));
}
