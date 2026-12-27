using JassSharp.Emit;
using JassSharp.Syntax;
using Xunit;

namespace JassSharp.Compiler.Tests;

public sealed class CollectionInitializerTests
{
    private static NsUnit Parse(string body) =>
        new Parser(new Lexer("namespace Demo { " + body + " }").Lex()).ParseNamespace();

    private static string Compile(string body, bool headless = true)
    {
        var unit = Parse(body);
        string? previous = null;
        for (int i = 0; i < 2; i++)
        {
            Assert.DoesNotContain(Checker.Check(unit, implicitWarcraft3: !headless, strictUnknownCalls: true),
                d => d.Severity == "error");
            var lua = new Codegen(headless).Emit(unit);
            if (previous is not null) Assert.Equal(previous, lua);
            previous = lua;
        }
        return previous!;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TargetTypingPropagatesIntoPropertiesConstructorsAndElements(bool headless)
    {
        var lua = Compile("""
            class Item {
                public int Id;
                public Item() {}
                public Item(int id) { Id = id; }
            }
            class Pack {
                public Item First;
                public List<Item> Items { get; set; }
                public Pack(Item item) { First = item; }
            }
            Pack Make() => new(new(1)) { Items = new() { new(2), new() { Id = 3 }, } };
            void Use(Item item) {}
            void Run() { Item x = new(); x = new(4); Use(new(5)); }
            """, headless);
        foreach (int id in new[] { 1, 2, 4, 5 }) Assert.Contains($".new__1({id})", lua);
        Assert.Contains(".Id = 3", lua);
    }

    [Fact]
    public void LiteralsUseLuaTablesAndReadonlyStructsCanStillBeScalarized()
    {
        var lua = Compile("""
            readonly struct P(int X, int Y);
            int Sum() {
                int[] numbers = { 1, 2, 3, };
                List<int> weights = new() { 4, 5 };
                P p = new(6, 7);
                return p.X + p.Y;
            }
            """);
        Assert.Contains("local numbers = ({1, 2, 3})", lua);
        Assert.Contains("local weights = ({4, 5})", lua);
        Assert.DoesNotContain("__collection_", lua);
        Assert.Contains("__jasssharp_component_", lua);
    }

    [Fact]
    public void IndexingTemporaryCollectionsFromEndSharesOneHelper()
    {
        var lua = Compile("""
            int A(Func<int> roll) => new List<int> { roll(), roll() }[^1];
            int B(Func<int> roll) => new int[] { roll(), roll() }[^2];
            """);
        Assert.Equal(1, lua.Split("local function __collection_from_end(").Length - 1);
        Assert.Equal(4, lua.Split("roll()").Length - 1);
        Assert.DoesNotContain("(function(", lua);
    }

    [Fact]
    public void DictionaryAddAndIndexerWritesRemainDistinct()
    {
        var lua = Compile("""
            Dictionary<int, string> Build() {
                Dictionary<int, string> d = { { 1, "one" }, [1] = "ONE", [2] = null };
                return d;
            }
            """);
        Assert.Contains("__dictionary_add(d, 1, \"one\")", lua);
        Assert.Contains("__dictionary_set(d, 1, \"ONE\")", lua);
        Assert.Contains("__dictionary_set(d, 2, nil)", lua);
    }

    [Fact]
    public void ContextualCallbacksAndOverloads()
    {
        var lua = Compile("""
            class Item { public int Level; }
            class Ops {
                public static int Read(Item x) => x.Level;
                public static int Read(int x) => x;
            }
            int Run() {
                List<Func<int, int>> transforms = { n => n + 1 };
                return Ops.Read(new() { Level = 2 });
            }
            """);
        Assert.Contains("function(n)", lua);
        Assert.Contains(".Level = 2", lua);
    }

    [Theory]
    [InlineData("void F() { var value = new(); }", "целевой тип")]
    [InlineData("int F() => new();", "целевой тип")]
    [InlineData("interface I {} I F() => new();", "целевой тип")]
    [InlineData("class A { A(int n) {} } A F() => new();", "целевой тип")]
    [InlineData("void F() { int[] a = { true }; }", "ожидался тип int")]
    [InlineData("void F() { Queue<int> q = new() { false }; }", "ожидался тип int")]
    [InlineData("void F() { List<int> x = { { 1, 2 } }; }", "только для Dictionary")]
    [InlineData("void F() { Dictionary<int, int> d = { 2 }; }", "Dictionary ожидает")]
    [InlineData("void F() { Dictionary<int, int> d = { [true] = 3 }; }", "ожидался тип int")]
    [InlineData("void F() { Dictionary<int, string> d = { { 1, 2 } }; }", "ожидался тип string")]
    [InlineData("void F() { Dictionary<int, int> d = { [null] = 3 }; }", "ключ Dictionary")]
    [InlineData("void F() { Dictionary<int, string> d = { { 1, null } }; }", "Dictionary.Add")]
    [InlineData("class A {} A F() => new() { 10 };", "инициализатор коллекции")]
    [InlineData("class A {} class B {} class C { static int F(A a) => 1; static int F(B b) => 2; } int G() => C.F(new());", "неоднозначная")]
    public void RejectsInvalidTargetsAndElements(string source, string message)
    {
        Assert.Contains(Checker.Check(Parse(source), implicitWarcraft3: false),
            d => d.Severity == "error" && d.Message.Contains(message));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BracketsUseTheExistingCollectionBackend(bool headless)
    {
        string program = """
            class Set { public List<int> Values { get; set; } }
            int First(int[] data) => data[0];
            List<int> Make() => [1, 2, 3,];
            void Run() {
                int[] a = [];
                a = { 3, 4 };
                a = [5, 6];
                Set s = new() { Values = [First([7, 8]), 9] };
                List<List<int>> grid = [[10], [], [11, 12]];
                Dictionary<int, List<int>> d = [ [a[0]] = [13], { 2, [14] } ];
                List<Func<int, int>> fs = [x => x + 1];
            }
            """;
        var lua = Compile(program, headless);
        Assert.Contains("a = ({5, 6})", lua);
        Assert.Contains("return ({1, 2, 3})", lua);
        Assert.Contains("__dictionary_set(d, a[0 + 1], ({13}))", lua);
        Assert.Contains("__dictionary_add(d, 2, ({14}))", lua);
        Assert.Contains("function(x)", lua);
    }

    [Theory]
    [InlineData("void F() { var values = [1, 2]; }", "целевой тип")]
    [InlineData("class A {} A F() => [];", "целевой тип")]
    [InlineData("int F() => [1];", "целевой тип")]
    [InlineData("List<int> F() => [true];", "ожидался тип int")]
    [InlineData("Dictionary<int, int> F() => [1, 2];", "Dictionary ожидает")]
    public void BracketsRequireACompatibleTarget(string code, string expected)
    {
        Assert.Contains(Checker.Check(Parse(code), implicitWarcraft3: false),
            d => d.Severity == "error" && d.Message.Contains(expected));
    }

    [Fact]
    public void RejectsMixedInitializerSyntax()
    {
        Assert.Throws<ParseException>(() => Parse("void F() { var x = new List<int> { 1, Count = 2 }; }"));
    }
}
