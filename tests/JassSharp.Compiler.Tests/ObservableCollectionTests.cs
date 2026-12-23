using JassSharp.Emit;
using JassSharp.Syntax;
using Xunit;

namespace JassSharp.Compiler.Tests;

public sealed class ObservableCollectionTests
{
    private static NsUnit Parse(string statement) => new Parser(new Lexer(
        "namespace N { void Run() { var items = new ObservableCollection<int>(); " + statement + " } }"
    ).Lex()).ParseNamespace();

    [Fact]
    public void NestedTypeArgumentsDoNotChangeShiftExpressions()
    {
        var unit = Parse("""
            Action<CollectionChange<int>> handler = change => { int value = change.NewItem; };
            items.CollectionChanged += handler;
            items.Add(16 >> 2);
            items[^1] = items[0] + 1;
            items.CollectionChanged -= handler;
            """);
        Assert.DoesNotContain(Checker.Check(unit, implicitWarcraft3: false), d => d.Severity == "error");
        var lua = new Codegen(headless: true).Emit(unit);
        Assert.Contains("items.CollectionChanged:add(handler)", lua);
        Assert.Contains("items.CollectionChanged:remove(handler)", lua);
        Assert.Contains("items:set(1, true,", lua);
        Assert.Contains("16 >> 2", lua);
    }

    [Fact]
    public void ParsingNestedCallbacksDoesNotRewriteTheSharedTokenStream()
    {
        var tokens = new Lexer("namespace N { void Run(Action<CollectionChange<int>> handler) {} }").Lex();
        var snapshot = tokens.ToArray();
        new Parser(tokens).ParseNamespace();
        Assert.Equal(snapshot, tokens.ToArray());
        new Parser(tokens).ParseNamespace();
    }

    [Theory]
    [InlineData("items.Add(true);", "аргумент")]
    [InlineData("items[0] = true;", "присваивание")]
    [InlineData("items.CollectionChanged += change => { bool bad = change.NewItem; };", "ожидался тип bool")]
    [InlineData("items.CollectionChanged += change => { change.Index = 5; };", "для чтения")]
    [InlineData("items.CollectionChanged(null);", "только объявивший")]
    [InlineData("items.Count = 3;", "для чтения")]
    [InlineData("items.Insert(0);", "ожидалось 2")]
    public void RejectsInvalidOperations(string statement, string expected)
    {
        Assert.Contains(Checker.Check(Parse(statement), implicitWarcraft3: false),
            d => d.Severity == "error" && d.Message.Contains(expected));
    }
}
