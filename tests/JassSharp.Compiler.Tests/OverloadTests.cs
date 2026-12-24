using JassSharp.Emit;
using JassSharp.Syntax;
using Xunit;

namespace JassSharp.Compiler.Tests;

public sealed class OverloadTests
{
    private static NsUnit Parse(string source) => new Parser(new Lexer("namespace Test { " + source + " }").Lex()).ParseNamespace();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DirectCallsPreferExactTypesWithoutRuntimeDispatch(bool headless)
    {
        var unit = Parse("""
            class Sample {
                public Sample(int x) { }
                public Sample() : this(0) { }
                public int Read(int n) => n;
                public string Read(string text) => text;
                public static float Scale(float n) => n;
                public static int Scale(int n) => n;
            }
            void Run() {
                var s = new Sample(7);
                int n = Sample.Scale(s.Read(5));
                string name = s.Read("meter");
            }
            """);
        Assert.DoesNotContain(Checker.Check(unit, implicitWarcraft3: !headless), d => d.Severity == "error");
        var lua = new Codegen(headless).Emit(unit);
        Assert.Contains(".new__1(7)", lua);
        Assert.Contains(".__init__1(self, 0)", lua);
        Assert.Contains(".__jasssharp_overload_1_Scale(s:Read(5))", lua);
        Assert.Contains("s:__jasssharp_overload_1_Read(\"meter\")", lua);
        Assert.DoesNotContain("type(", lua);
        Assert.DoesNotContain("select(", lua);
        Assert.DoesNotContain("table.pack", lua);
    }

    [Theory]
    [InlineData("class C { C() : this(1) {} C(int x) : this() {} }", "цикл")]
    [InlineData("class C { C() : base() {} }", "базовый класс")]
    [InlineData("class C { C() : this(Value) {} int Value; C(int v) {} }", "до вызова")]
    [InlineData("class C { C(int a) {} C(int b) {} }", "duplicate constructor")]
    [InlineData("class C { int F(int x) => x; string F(int y) => \"\"; }", "duplicate method")]
    [InlineData("class C { C(bool a) {} C(string b) {} } void Run() { var c = new C(1); }", "нет подходящей")]
    [InlineData("class C { void F(string a) {} void F(C b) {} void Run() { F(null); } }", "неоднозначная")]
    [InlineData("class C { void F(float x, int y) {} void F(int x, float y) {} void Run() { F(1,1); } }", "неоднозначная")]
    [InlineData("class A { A(int x) {} } class B : A { B() {} }", "parameterless constructor")]
    [InlineData("class A { A(int x) {} } class B : A { B() : base(true) {} }", "ожидался тип int")]
    [InlineData("class C { C(int x) {} } void Run() { var c = new C(); }", "ожидалось 1")]
    public void InvalidOverloadsAndInitializersAreRejected(string source, string fragment)
    {
        Assert.Contains(Checker.Check(Parse(source), implicitWarcraft3: false),
            d => d.Severity == "error" && d.Message.Contains(fragment));
    }

    [Fact]
    public void SpecializesGenericOverloadParametersAndInfersTheSelectedReturnType()
    {
        var unit = Parse("""
            class Box<T> {
                T Value;
                Box() {}
                Box(T initial) { Value = initial; }
                int Get(int fallback) => fallback;
                T Get() => Value;
            }
            void Run() {
                var box = new Box<string>("label");
                bool invalid = box.Get();
            }
            """);
        Assert.Contains(Checker.Check(unit, implicitWarcraft3: false),
            d => d.Severity == "error" && d.Message.Contains("получен string"));
    }
}
