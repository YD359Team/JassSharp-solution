using JassSharp.Emit;
using JassSharp.Syntax;
using Xunit;

namespace JassSharp.Compiler.Tests;

public sealed class ObjectInitializerTests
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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CallsOverloadedConstructorAndWritesInheritedMembersOnceInOrder(bool headless)
    {
        var lua = Compile("""
            class Base { public int Level { get; set; } }
            class Hero : Base {
                public int Damage;
                public Hero() {}
                public Hero(int id) { Damage = id; }
            }
            Hero Create(Func<int> next) {
                var hero = new Hero(next()) { Level = next(), Damage = next(), };
                return hero;
            }
            """, headless);
        var body = lua.Split("function Create(")[1].Split("\nend")[0];
        Assert.Contains(".new__1(next())", body);
        Assert.Contains("hero.Level = next()", body);
        Assert.Contains("hero.Damage = next()", body);
        Assert.True(body.IndexOf("hero.Level", StringComparison.Ordinal) < body.IndexOf("hero.Damage", StringComparison.Ordinal));
        Assert.Equal(3, body.Split("next()").Length - 1);
        Assert.DoesNotContain("function(", body);
    }

    [Fact]
    public void GenericPropertiesAndNestedExpressionsUseTheBoundType()
    {
        var lua = Compile("""
            class Box<T> { public T Value { get; set; } }
            class Pair { public Box<int> Left; public Box<int> Right; }
            int Read(Pair pair) => pair.Left.Value + pair.Right.Value;
            int Run(int __jasssharp_init) => Read(new Pair() {
                Left = new Box<int> { Value = __jasssharp_init },
                Right = new Box<int>() { Value = 5 }
            });
            """);
        Assert.Contains(".Value = __jasssharp_init", lua);
        Assert.DoesNotContain("function(__jasssharp_init)", lua);
    }

    [Fact]
    public void AllowsPrivateSettersInsideDeclaringTypeAndContextualLambdas()
    {
        var lua = Compile("""
            class Filter {
                public int Id { get; private set; }
                public Func<int, int> Apply { get; set; }
                public static Filter Make() => new Filter { Id = 4, Apply = n => n * 2 };
            }
            """);
        Assert.Contains(".Id = 4", lua);
        Assert.Matches(@"\.Apply\s*=\s*function\(n\)", lua);
    }

    [Theory]
    [InlineData("new Hero { Name = 2 }", "ожидался тип string")]
    [InlineData("new Hero { Id = 2 }", "только для чтения")]
    [InlineData("new Hero { Level = 1 }", "private set")]
    [InlineData("new Hero { secret = 1 }", "private")]
    [InlineData("new Hero { Name = \"A\", Name = \"B\" }", "повторная")]
    [InlineData("new Hero { Missing = 1 }", "экземпляра")]
    [InlineData("new Hero { Update = 1 }", "экземпляра")]
    [InlineData("new Hero { Changed = null }", "экземпляра")]
    [InlineData("new Hero { Shared = 1 }", "экземпляра")]
    [InlineData("new Point(0) { X = 1 }", "только для чтения")]
    [InlineData("new Box<int>() { Value = true }", "ожидался тип int")]
    [InlineData("new List<int>() { Count = 2 }", "экземпляра")]
    public void RejectsInvalidInitializers(string expression, string expected)
    {
        var unit = Parse("""
            readonly struct Point(int X);
            class Box<T> { public T Value { get; set; } }
            class Hero {
                public string Name { get; set; }
                public int Id { get; }
                public int Level { get; private set; }
                private int secret;
                public static int Shared;
                public event Action Changed;
                public void Update() {}
            }
            """ + " void Test() { var x = " + expression + "; }");
        Assert.Contains(Checker.Check(unit, implicitWarcraft3: false),
            d => d.Severity == "error" && d.Message.Contains(expected));
    }
}
