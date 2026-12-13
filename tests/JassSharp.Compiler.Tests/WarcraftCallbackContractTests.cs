using Xunit;
using JassSharp;
using JassSharp.Syntax;

namespace JassSharp.Compiler.Tests;

public sealed class WarcraftCallbackContractTests
{
    [Fact]
    public void ConditionAndFilter_RequireBooleanZeroArgumentCallbacks()
    {
        var unit = Parse("""
            using Warcraft3;
            namespace WarcraftCallbackContractTests
            {
                bool IsEligible() { return true; }

                void OnStart()
                {
                    Condition(IsEligible);
                    Filter(IsEligible);
                }
            }
            """);

        var errors = Checker.Check(unit).Where(d => d.Severity == "error").ToArray();
        Assert.Empty(errors);
    }

    [Fact]
    public void ConditionAndFilter_RejectVoidOrNonBooleanCallbacks()
    {
        var unit = Parse("""
            using Warcraft3;
            namespace WarcraftCallbackContractTests
            {
                void NoResult() { }
                int WrongResult() { return 1; }

                void OnStart()
                {
                    Condition(NoResult);
                    Filter(WrongResult);
                }
            }
            """);

        var errors = Checker.Check(unit).Where(d => d.Severity == "error").ToArray();
        Assert.Contains(errors, error => error.Message.Contains("возвращаемый тип bool"));
        Assert.Contains(errors, error => error.Message.Contains("возвращаемый тип bool"));
    }

    [Fact]
    public void WarcraftActionCallbacks_RequireVoidZeroArgumentMethods()
    {
        var unit = Parse("""
            using Warcraft3;
            namespace WarcraftCallbackContractTests
            {
                void OnAction() { }
                void WrongParameters(int value) { }
                int WrongReturn() { return 1; }

                void OnStart()
                {
                    TriggerAddAction(CreateTrigger(), OnAction);
                    TimerStart(CreateTimer(), 1.0, false, OnAction);
                    TriggerAddAction(CreateTrigger(), WrongParameters);
                    TriggerAddAction(CreateTrigger(), WrongReturn);
                }
            }
            """);

        var errors = Checker.Check(unit).Where(d => d.Severity == "error").ToArray();
        Assert.Contains(errors, error => error.Message.Contains("ожидалось 0 параметров"));
        Assert.Contains(errors, error => error.Message.Contains("возвращаемый тип void"));
    }

    private static NsUnit Parse(string source) =>
        new Parser(new Lexer(source).Lex()).ParseNamespace();
}
