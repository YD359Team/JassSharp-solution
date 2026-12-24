using JassSharp.Emit;
using JassSharp.Syntax;
using Xunit;

namespace JassSharp.Compiler.Tests;

public sealed class PropertyTests
{
    private static NsUnit Parse(string code) =>
        new Parser(new Lexer("namespace Demo { " + code + " }").Lex()).ParseNamespace();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SupportsPropertiesAndEventNotificationsInBothModes(bool headless)
    {
        var unit = Parse("""
            interface IStats { int Health { get; set; } }
            class Hero : IStats {
                public event Action<string> PropertyChanged;
                public string Name { get; set; }
                public int Id { get; }
                public Hero(int id) { this.Id = id; }
                private int _health;
                public int Health {
                    get => _health;
                    set {
                        if (_health == value) return;
                        _health = value;
                        PropertyChanged(nameof(Health));
                    }
                }
                public bool Alive => Health > 0;
            }
            void Heal(IStats target) { target.Health += 10; }
            """);
        Assert.DoesNotContain(Checker.Check(unit, implicitWarcraft3: !headless), d => d.Severity == "error");
        var lua = new Codegen(headless).Emit(unit);
        Assert.Contains("function __get.Health(self)", lua);
        Assert.Contains("function __set.Health(self, value)", lua);
        Assert.Contains("self.PropertyChanged(\"Health\")", lua);
        Assert.DoesNotContain("__get.Name(", lua);
    }

    [Fact]
    public void ExpressionSetterAndBlockGetterMayUseInstanceMembers()
    {
        var unit = Parse("""
            class Meter {
                int stored;
                int Value { get { return stored; } set => stored = value; }
                int Changes { get; private set; }
                void Update(int next) { Value = next; Changes++; }
            }
            """);
        Assert.DoesNotContain(Checker.Check(unit), d => d.Severity == "error");
        Assert.Contains("self.stored = value", new Codegen().Emit(unit));
    }

    [Theory]
    [InlineData("class C { int P => 1; void Run() { P++; } }", "только для чтения")]
    [InlineData("class C { int P { get; } C(C other) { other.P = 3; } }", "только для чтения")]
    [InlineData("class C { int P { get; } C() { Action later = () => { P = 3; }; } }", "только для чтения")]
    [InlineData("class C { int P { get; private set; } } void Run(C x) { x.P = 3; }", "private set")]
    [InlineData("class C { int P => true; }", "ожидался тип int")]
    [InlineData("class C { int P { get { if (true) return 1; } } }", "на всех путях")]
    [InlineData("class C { int P { get => 0; set { bool bad = value; } } }", "ожидался тип bool")]
    [InlineData("class C { int P { get; set; } } void Run() { C.P = 1; }", "экземпляр")]
    [InlineData("class C { int P { get; set; } } void Run(C c) { c.P = true; }", "ожидался тип int")]
    [InlineData("class C { int P => 1; int P() => 1; }", "конфликтует")]
    [InlineData("interface I { int P { get; } } class C : I { int P; }", "must implement property")]
    [InlineData("interface I { int P { get; set; } } class C : I { int P { get; private set; } }", "must implement property")]
    [InlineData("interface I { int P { get; } } void Run(I x) { x.P = 0; }", "только для чтения")]
    public void RejectsInvalidAccessAndContracts(string code, string message)
    {
        Assert.Contains(Checker.Check(Parse(code), implicitWarcraft3: false),
            d => d.Severity == "error" && d.Message.Contains(message));
    }

    [Fact]
    public void CompoundAssignmentPreservesReceiverAndUserLocals()
    {
        var unit = Parse("""
            class Meter { int Value { get; set; } }
            void Add(Func<Meter> current, int __jasssharp_receiver) {
                current().Value += __jasssharp_receiver;
            }
            """);
        Assert.DoesNotContain(Checker.Check(unit), d => d.Severity == "error");
        var lua = new Codegen().Emit(unit);
        Assert.Equal(1, lua.Split("current()").Length - 1);
        Assert.Contains("local __jasssharp_receiver_ = current()", lua);
    }

    [Theory]
    [InlineData("int P { set; }")]
    [InlineData("int P { get; get; }")]
    [InlineData("int P { get; set { } }")]
    [InlineData("static int P { get; set; }")]
    public void RejectsMalformedProperties(string member) =>
        Assert.Throws<ParseException>(() => Parse("class C { " + member + " }"));
}
