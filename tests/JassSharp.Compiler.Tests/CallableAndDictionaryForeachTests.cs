using Xunit;
using JassSharp;
using JassSharp.Emit;
using JassSharp.Syntax;

namespace JassSharp.Compiler.Tests;

public sealed class CallableTests
{
    [Fact]
    public void ActionLambda_CanBeAssignedInvokedAndPassedAsCallback()
    {
        var unit = Parse("""
            namespace CallableTests
            {
                void Visit(Action<int> callback)
                {
                    callback(7);
                }

                void OnStart()
                {
                    Action<int> callback = (int value) =>
                    {
                        Print(value);
                    };
                    Visit(callback);
                }
            }
            """);

        var errors = Checker.Check(unit).Where(d => d.Severity == "error").ToArray();
        Assert.Empty(errors);

        var lua = new Codegen().Emit(unit);
        Assert.Contains("local callback = function(value)", lua);
        Assert.Contains("callback(7)", lua);
        Assert.Contains("Visit(callback)", lua);
    }

    [Fact]
    public void FuncLambda_ReturnTypeIsCheckedAndCanBeInvoked()
    {
        var unit = Parse("""
            namespace CallableTests
            {
                void OnStart()
                {
                    Func<int, int> increment = (int value) =>
                    {
                        return value + 1;
                    };
                    int result = increment(4);
                }
            }
            """);

        var errors = Checker.Check(unit).Where(d => d.Severity == "error").ToArray();
        Assert.Empty(errors);

        var lua = new Codegen().Emit(unit);
        Assert.Contains("local increment = function(value)", lua);
        Assert.Contains("increment(4)", lua);
    }

    [Fact]
    public void ActionLambda_RejectsIncompatibleParameterType()
    {
        var unit = Parse("""
            namespace CallableTests
            {
                void OnStart()
                {
                    Action<int> callback = (string value) =>
                    {
                        Print(value);
                    };
                }
            }
            """);

        var errors = Checker.Check(unit).Where(d => d.Severity == "error").ToArray();
        Assert.Contains(errors, d => d.Message.Contains("callback: параметр 1"));
    }

    [Fact]
    public void ActionLambda_RejectsWrongParameterCount()
    {
        var unit = Parse("""
            namespace CallableTests
            {
                void OnStart()
                {
                    Action<int> callback = () =>
                    {
                        Print("wrong");
                    };
                }
            }
            """);

        var errors = Checker.Check(unit).Where(d => d.Severity == "error").ToArray();
        Assert.Contains(errors, d => d.Message.Contains("callback: ожидалось 1 параметров"));
    }

    private static NsUnit Parse(string source) =>
        new Parser(new Lexer(source).Lex()).ParseNamespace();
}

public sealed class DictionaryForeachTests
{
    [Fact]
    public void InferredDictionaryForeach_EmitsPairsAndTypedKeyValuePair()
    {
        var unit = Parse("""
            namespace DictionaryForeachTests
            {
                void OnStart()
                {
                    Dictionary<int, string> values = new Dictionary<int, string>();
                    values.Add(1, "one");
                    foreach (var pair in values)
                    {
                        Print(pair.Key, pair.Value);
                    }
                }
            }
            """);

        var errors = Checker.Check(unit).Where(d => d.Severity == "error").ToArray();
        Assert.Empty(errors);

        var lua = new Codegen().Emit(unit);
        Assert.Contains("pairs(__foreachCollection", lua);
        Assert.Contains("Key =", lua);
        Assert.Contains("Value =", lua);
    }

    [Fact]
    public void ExplicitKeyValuePairDictionaryForeach_IsAccepted()
    {
        var unit = Parse("""
            namespace DictionaryForeachTests
            {
                void OnStart()
                {
                    Dictionary<int, string> values = new Dictionary<int, string>();
                    foreach (KeyValuePair<int, string> pair in values)
                    {
                        Print(pair.Key, pair.Value);
                    }
                }
            }
            """);

        var errors = Checker.Check(unit).Where(d => d.Severity == "error").ToArray();
        Assert.Empty(errors);
    }

    private static NsUnit Parse(string source) =>
        new Parser(new Lexer(source).Lex()).ParseNamespace();
}
