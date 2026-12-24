using JassSharp.Emit;
using JassSharp.Syntax;
using Xunit;

namespace JassSharp.Compiler.Tests;

public sealed class EventTests
{
    private static NsUnit Parse(string source) => new Parser(new Lexer(source).Lex()).ParseNamespace();

    [Fact]
    public void NativeEventHandleAndManagedEventCoexist()
    {
        var unit = Parse("""
            namespace Demo {
                using Warcraft3;
                class Listener {
                    private event handle;
                    public event Action<int> Changed;
                    public event Handle() => handle;
                    public void Raise(int value) { this.Changed(value); }
                }
            }
            """);
        Assert.DoesNotContain(Checker.Check(unit), d => d.Severity == "error");
        var lua = new Codegen().Emit(unit);
        Assert.Contains("self.Changed = __jasssharp_event()", lua);
        Assert.DoesNotContain("self.handle = __jasssharp_event()", lua);
    }

    [Theory]
    [InlineData("Source.Changed += OnHit;", "требуется экземпляр")]
    [InlineData("s.Changed(1);", "только объявивший")]
    [InlineData("s.Changed = null;", "только += и -=")]
    [InlineData("s.Changed = s.Changed + OnHit;", "только += и -=")]
    [InlineData("var bad = s.Changed;", "чтение события")]
    [InlineData("s.Changed += () => { };", "ожидалось 1")]
    [InlineData("s.Changed += 7;", "Action<int>")]
    [InlineData("s.Changed += MissingHandler;", "неизвестный обработчик")]
    [InlineData("s.Changed += x => { bool bad = x; };", "ожидался тип bool")]
    public void RejectsInvalidEventUse(string statement, string expected)
    {
        var unit = Parse("namespace N { class Source { public event Action<int> Changed; } " +
            "void OnHit(int x) {} void Run(Source s) { " + statement + " } }");
        Assert.Contains(Checker.Check(unit, implicitWarcraft3: false),
            d => d.Severity == "error" && d.Message.Contains(expected));
    }

    [Fact]
    public void OnlyVoidDelegatesCanBeEvents()
    {
        var unit = Parse("namespace N { class Source { event Func<int> Changed; } }");
        Assert.Contains(Checker.Check(unit), d => d.Severity == "error" && d.Message.Contains("void"));
    }

    [Fact]
    public void InterfaceEventsAcceptInheritedImplementationsAndLowerSubscriptions()
    {
        var unit = Parse("""
            namespace Demo {
                interface ISource { event Action<int> Changed; }
                interface IChild : ISource { }
                class Base { public event Action<int> Changed; }
                class Source : Base, IChild { }
                void Listen(IChild source, Action<int> callback) {
                    source.Changed += callback;
                    source.Changed -= callback;
                }
            }
            """);
        Assert.DoesNotContain(Checker.Check(unit, implicitWarcraft3: false), d => d.Severity == "error");
        var lua = new Codegen().Emit(unit);
        Assert.Contains("source.Changed:add(callback)", lua);
        Assert.Contains("source.Changed:remove(callback)", lua);
    }

    [Theory]
    [InlineData("class C : I { }", "must implement event")]
    [InlineData("class C : I { Action<int> Changed; }", "must implement event")]
    [InlineData("class C : I { event Action<string> Changed; }", "must implement event")]
    [InlineData("interface J : I { event Action<string> Changed; }", "conflicting members")]
    [InlineData("interface J : I { void Changed(); }", "conflicting members")]
    [InlineData("interface J { event Func<int> Changed; }", "void")]
    [InlineData("void Run(I s) { s.Changed(1); }", "только объявивший")]
    [InlineData("void Run(I s) { s.Changed += x => { bool bad = x; }; }", "ожидался тип bool")]
    public void RejectsBrokenInterfaceEvents(string declaration, string expected)
    {
        var unit = Parse("namespace Demo { interface I { event Action<int> Changed; } " + declaration + " }");
        Assert.Contains(Checker.Check(unit, implicitWarcraft3: false),
            d => d.Severity == "error" && d.Message.Contains(expected));
    }
}
