using JassSharp.Emit;
using JassSharp.Syntax;
using Xunit;

namespace JassSharp.Compiler.Tests;

public sealed class ContextualLambdaTests
{
    private static NsUnit Parse(string source) => new Parser(new Lexer(source).Lex()).ParseNamespace();

    [Fact]
    public void NamedDelegateAndInferredInstanceTypesSurviveRepeatedAnalysis()
    {
        var unit = Parse("""
            namespace Portable
            {
                class Item { int Price() => 42; }
                delegate int Selector(Item item);
                Selector Build(int bonus) => item => item.Price() + bonus;
                int Run()
                {
                    Selector select = Build(1);
                    List<Selector> selectors = new List<Selector>();
                    selectors.Add(item => item.Price());
                    Func<int, int, int> sum = (a, b) => a + b;
                    sum = (x, y) => { return (x + y); };
                    return sum(select(new Item()), 2);
                }
            }
            """);
        for (int i = 0; i < 2; i++)
        {
            Assert.DoesNotContain(Checker.Check(unit, implicitWarcraft3: false, strictUnknownCalls: true),
                d => d.Severity == "error");
            var lua = new Codegen(headless: true).Emit(unit);
            Assert.Contains("function(item)", lua);
            Assert.Contains("item:Price()", lua);
            Assert.Contains("function(x, y)", lua);
        }
    }

    [Fact]
    public void ActionExpressionDiscardsTheResultOfACall()
    {
        var unit = Parse("""
            namespace Portable
            {
                int Log(int value) => value;
                class Sink { Sink(Action<int> callback) { callback(42); } }
                void Run()
                {
                    Sink sink = new Sink(value => Log(value));
                    Func<int> answer = () => 42;
                    Func<int, int> twice = (int x) => x * 2;
                }
            }
            """);
        Assert.DoesNotContain(Checker.Check(unit, implicitWarcraft3: false), d => d.Severity == "error");
        var lua = new Codegen(headless: true).Emit(unit);
        Assert.Contains("Log(value)", lua);
        Assert.DoesNotContain("return Log(value)", lua);
        Assert.Contains("return 42", lua);
    }

    [Theory]
    [InlineData("Func<int, bool> f = x => x;", "return:")]
    [InlineData("Func<int, int> f = (x, y) => x;", "ожидалось 1")]
    [InlineData("Func<int, int, int> f = (x, x) => x;", "повторное объявление")]
    [InlineData("Action<int> f = x => x + 1;", "вызов или блок")]
    [InlineData("var f = x => x;", "без сигнатуры")]
    [InlineData("Func<int, int> f = x => { bool wrong = x; return x; };", "ожидался тип bool")]
    public void ReportsInvalidTargetsAndBodies(string statement, string expected)
    {
        var unit = Parse("namespace Test { void Run() { " + statement + " } }");
        Assert.Contains(Checker.Check(unit, implicitWarcraft3: false),
            d => d.Severity == "error" && d.Message.Contains(expected));
    }
}
