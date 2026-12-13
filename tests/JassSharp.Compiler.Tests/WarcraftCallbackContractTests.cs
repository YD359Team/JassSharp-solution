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
            namespace WarcraftCallbackContractTests
            {
                using Warcraft3;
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
            namespace WarcraftCallbackContractTests
            {
                using Warcraft3;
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
        Assert.Equal(2, errors.Count(error => error.Message.Contains("возвращаемый тип bool")));
    }

    [Fact]
    public void WarcraftActionCallbacks_RequireVoidZeroArgumentMethods()
    {
        var unit = Parse("""
            namespace WarcraftCallbackContractTests
            {
                using Warcraft3;
                void OnAction() { }
                void WrongParameters(int value) { }
                int WrongReturn() { return 1; }

                void OnStart()
                {
                    TriggerAddAction(CreateTrigger(), OnAction);
                    TimerStart(CreateTimer(), 1.0, false, OnAction);
                    ForGroup(CreateGroup(), OnAction);
                    ForForce(CreateForce(), OnAction);
                    EnumDestructablesInRect(Rect(0.0, 0.0, 100.0, 100.0), null, OnAction);
                    EnumItemsInRect(Rect(0.0, 0.0, 100.0, 100.0), null, OnAction);
                    TriggerAddAction(CreateTrigger(), WrongParameters);
                    TriggerAddAction(CreateTrigger(), WrongReturn);
                }
            }
            """);

        var errors = Checker.Check(unit).Where(d => d.Severity == "error").ToArray();
        Assert.Contains(errors, error => error.Message.Contains("ожидалось 0 параметров"));
        Assert.Contains(errors, error => error.Message.Contains("возвращаемый тип void"));
    }

    [Fact]
    public void NamedDelegateValues_AreValidatedAgainstWarcraftCallbackContracts()
    {
        var unit = Parse("""
            namespace WarcraftCallbackContractTests
            {
                using Warcraft3;
                delegate bool EligibilityPredicate();
                delegate void UnitAction();
                delegate int InvalidPredicate();
                delegate void InvalidAction(int value);

                bool IsEligible() { return true; }
                void OnAction() { }

                void OnStart()
                {
                    EligibilityPredicate predicate = IsEligible;
                    UnitAction action = OnAction;
                    InvalidPredicate invalidPredicate = InvalidPredicateMethod;
                    InvalidAction invalidAction = InvalidActionMethod;

                    Condition(predicate);
                    Filter(predicate);
                    TriggerAddAction(CreateTrigger(), action);
                    Condition(invalidPredicate);
                    TriggerAddAction(CreateTrigger(), invalidAction);
                }

                int InvalidPredicateMethod() { return 1; }
                void InvalidActionMethod(int value) { }
            }
            """);

        var errors = Checker.Check(unit).Where(d => d.Severity == "error").ToArray();
        Assert.Equal(2, errors.Length);
        Assert.Contains(errors, error => error.Message.Contains("возвращаемый тип bool"));
        Assert.Contains(errors, error => error.Message.Contains("ожидалось 0 параметров"));
    }

    [Fact]
    public void WarcraftCallbacks_AcceptZeroArgumentBlockLambdas()
    {
        var unit = Parse("""
            namespace WarcraftCallbackContractTests
            {
                using Warcraft3;
                void OnStart()
                {
                    Condition(() => { return true; });
                    Filter(() => { return false; });
                    TriggerAddAction(CreateTrigger(), () => { });
                    TimerStart(CreateTimer(), 1.0, false, () => { });
                }
            }
            """);

        var errors = Checker.Check(unit).Where(d => d.Severity == "error").ToArray();
        Assert.Empty(errors);
    }

    [Fact]
    public void WarcraftCallbacks_RejectBlockLambdasWithWrongReturnType()
    {
        var unit = Parse("""
            namespace WarcraftCallbackContractTests
            {
                using Warcraft3;
                void OnStart()
                {
                    Condition(() => { });
                    TriggerAddAction(CreateTrigger(), () => { return true; });
                }
            }
            """);

        var errors = Checker.Check(unit).Where(d => d.Severity == "error").ToArray();
        Assert.Equal(2, errors.Length);
    }

    private static NsUnit Parse(string source) =>
        new Parser(new Lexer(source.Trim()).Lex()).ParseNamespace();
}
