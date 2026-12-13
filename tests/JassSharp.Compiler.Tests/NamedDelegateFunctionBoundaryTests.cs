using Xunit;
using JassSharp;
using JassSharp.Emit;
using JassSharp.Syntax;

namespace JassSharp.Compiler.Tests;

public sealed class NamedDelegateFunctionBoundaryTests
{
    [Fact]
    public void NamedDelegate_CanBePassedAsParameterAndInvoked()
    {
        var unit = Parse("""
            namespace NamedDelegateFunctionBoundaryTests
            {
                delegate int DamageCalculator(int amount);

                int Double(int amount) { return amount * 2; }

                int Apply(DamageCalculator calculator, int amount)
                {
                    return calculator(amount);
                }

                void OnStart()
                {
                    int result = Apply(Double, 21);
                }
            }
            """);

        var errors = Checker.Check(unit).Where(d => d.Severity == "error").ToArray();
        Assert.Empty(errors);

        var lua = new Codegen().Emit(unit);
        Assert.Contains("function Apply(calculator, amount)", lua);
        Assert.Contains("return calculator(amount)", lua);
        Assert.Contains("Apply(Double, 21)", lua);
    }

    [Fact]
    public void NamedDelegate_CanBeReturnedFromGlobalFunction()
    {
        var unit = Parse("""
            namespace NamedDelegateFunctionBoundaryTests
            {
                delegate int DamageCalculator(int amount);

                int Double(int amount) { return amount * 2; }

                DamageCalculator GetCalculator()
                {
                    return Double;
                }

                void OnStart()
                {
                    DamageCalculator calculator = GetCalculator();
                    int result = calculator(21);
                }
            }
            """);

        var errors = Checker.Check(unit).Where(d => d.Severity == "error").ToArray();
        Assert.Empty(errors);

        var lua = new Codegen().Emit(unit);
        Assert.Contains("function GetCalculator()", lua);
        Assert.Contains("return Double", lua);
        Assert.Contains("GetCalculator()", lua);
        Assert.Contains("calculator(21)", lua);
    }

    [Fact]
    public void NamedDelegate_LambdaCanBePassedDirectlyAsParameter()
    {
        var unit = Parse("""
            namespace NamedDelegateFunctionBoundaryTests
            {
                delegate int DamageCalculator(int amount);

                int Apply(DamageCalculator calculator, int amount)
                {
                    return calculator(amount);
                }

                void OnStart()
                {
                    int result = Apply((int amount) =>
                    {
                        return amount + 5;
                    }, 10);
                }
            }
            """);

        var errors = Checker.Check(unit).Where(d => d.Severity == "error").ToArray();
        Assert.Empty(errors);

        var lua = new Codegen().Emit(unit);
        Assert.Contains("Apply(", lua);
        Assert.Contains("function(amount)", lua);
        Assert.Contains("amount", lua);
        Assert.Contains("5", lua);
    }

    [Fact]
    public void NamedDelegate_RejectsIncompatibleFunctionArgument()
    {
        var unit = Parse("""
            namespace NamedDelegateFunctionBoundaryTests
            {
                delegate int DamageCalculator(int amount);

                int Wrong(string amount) { return 0; }

                void Apply(DamageCalculator calculator) { }

                void OnStart()
                {
                    Apply(Wrong);
                }
            }
            """);

        var errors = Checker.Check(unit).Where(d => d.Severity == "error").ToArray();
        Assert.Contains(errors, error =>
            error.Message.Contains("параметр 1") ||
            error.Message.Contains("ожидался тип"));
    }

    private static NsUnit Parse(string source) =>
        new Parser(new Lexer(source).Lex()).ParseNamespace();
}
