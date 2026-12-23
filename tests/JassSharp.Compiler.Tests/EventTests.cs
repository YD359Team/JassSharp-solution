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
}
