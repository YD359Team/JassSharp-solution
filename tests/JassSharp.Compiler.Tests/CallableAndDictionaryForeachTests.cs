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
        Assert.Contains("function(value)", lua);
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
        Assert.Contains("function(value)", lua);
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

    [Fact]
    public void NamedDelegates_WorkInArrays()
    {
        var unit = Parse("""
            namespace NamedDelegateTests
            {
                delegate int DamageCalculator(int amount);

                int Double(int amount) { return amount * 2; }

                void OnStart()
                {
                    DamageCalculator[] calculators;
                    calculators[0] = Double;
                    int result = calculators[0](21);
                }
            }
            """);

        var errors = Checker.Check(unit).Where(d => d.Severity == "error").ToArray();
        Assert.Empty(errors);

        var lua = new Codegen().Emit(unit);
        Assert.Contains("calculators[0 + 1] = Double", lua);
        Assert.Contains("calculators[0 + 1](21)", lua);
    }

    [Fact]
    public void NamedDelegates_WorkInGenericCollections()
    {
        var unit = Parse("""
            namespace NamedDelegateTests
            {
                delegate int DamageCalculator(int amount);

                int Double(int amount) { return amount * 2; }

                void OnStart()
                {
                    List<DamageCalculator> calculators = new List<DamageCalculator>();
                    calculators.Add(Double);
                    DamageCalculator calculator = calculators[0];
                    int result = calculator(21);
                }
            }
            """);

        var errors = Checker.Check(unit).Where(d => d.Severity == "error").ToArray();
        Assert.Empty(errors);

        var lua = new Codegen().Emit(unit);
        Assert.Contains("table.insert(calculators, __collection_store(Double))", lua);
        Assert.Contains("__collection_load(calculators[0 + 1])", lua);
        Assert.Contains("calculator(21)", lua);
    }

    [Fact]
    public void NamedDelegates_RejectIncompatibleValuesInCollections()
    {
        var unit = Parse("""
            namespace NamedDelegateTests
            {
                delegate int DamageCalculator(int amount);

                void OnStart()
                {
                    List<DamageCalculator> calculators = new List<DamageCalculator>();
                    calculators.Add(42);
                }
            }
            """);

        var errors = Checker.Check(unit).Where(d => d.Severity == "error").ToArray();
        Assert.Contains(errors, error => error.Message.Contains("ожидался тип"));
    }

    private static NsUnit Parse(string source) =>
        new Parser(new Lexer(source).Lex()).ParseNamespace();
}

public sealed class NamedDelegateTests
{
    [Fact]
    public void NamedDelegates_SupportLambdasMethodGroupsAndInvocation()
    {
        var unit = Parse("""
            namespace NamedDelegateTests
            {
                delegate void UnitAction(int amount);
                delegate int DamageCalculator(int amount);

                void ApplyDamage(int amount)
                {
                    Print(amount);
                }

                void OnStart()
                {
                    UnitAction action = ApplyDamage;
                    action(25);

                    DamageCalculator calculate = (int amount) =>
                    {
                        return amount + 10;
                    };
                    int damage = calculate(50);
                }
            }
            """);

        var errors = Checker.Check(unit).Where(d => d.Severity == "error").ToArray();
        Assert.Empty(errors);

        var lua = new Codegen().Emit(unit);
        Assert.Contains("action = ApplyDamage", lua);
        Assert.Contains("action(25)", lua);
        Assert.Contains("calculate(50)", lua);
        Assert.DoesNotContain("NamedDelegateTests_UnitAction", lua);
    }

    [Fact]
    public void NamedDelegates_RejectIncompatibleLambdaAndMethodGroupSignatures()
    {
        var unit = Parse("""
            namespace NamedDelegateTests
            {
                delegate void UnitAction(int amount);
                delegate int DamageCalculator(int amount);

                void WrongParameter(string amount) { }
                void WrongReturn(int amount) { }

                void OnStart()
                {
                    UnitAction wrongParameter = (string amount) => { };
                    UnitAction wrongMethod = WrongParameter;
                    DamageCalculator wrongReturn = WrongReturn;
                }
            }
            """);

        var errors = Checker.Check(unit).Where(d => d.Severity == "error").ToArray();
        Assert.True(errors.Length >= 3, string.Join(Environment.NewLine, errors.Select(error => error.Message)));
    }

    [Fact]
    public void NamedDelegates_AreResolvedThroughNamespaceImports()
    {
        var contracts = Parse("""
            namespace Contracts
            {
                delegate int DamageCalculator(int amount);
            }
            """);
        var consumer = Parse("""
            namespace Consumer
            {
                using Contracts;

                int Double(int amount) { return amount * 2; }

                void OnStart()
                {
                    DamageCalculator calculator = Double;
                    int result = calculator(10);
                }
            }
            """);

        var errors = Checker.Check(consumer, imports: [contracts]).Where(d => d.Severity == "error").ToArray();
        Assert.Empty(errors);
    }

    [Fact]
    public void NamedDelegates_WorkAsClassFieldsAndFunctionReturnTypes()
    {
        var unit = Parse("""
            namespace NamedDelegateTests
            {
                delegate int DamageCalculator(int amount);

                class DamageService
                {
                    DamageCalculator Calculator;

                    DamageCalculator GetCalculator()
                    {
                        return Calculator;
                    }

                    void Configure()
                    {
                        Calculator = (int amount) =>
                        {
                            return amount + 5;
                        };
                        int result = Calculator(10);
                    }
                }

                void OnStart()
                {
                    DamageService service = new DamageService();
                    DamageCalculator calculator = service.GetCalculator();
                    int result = calculator(20);
                    string delegateName = nameof(DamageCalculator);
                }
            }
            """);

        var errors = Checker.Check(unit).Where(d => d.Severity == "error").ToArray();
        Assert.Empty(errors);

        var lua = new Codegen().Emit(unit);
        Assert.Contains("Calculator", lua);
        Assert.Contains("GetCalculator", lua);
        Assert.Contains("delegateName = \"DamageCalculator\"", lua);
    }

    [Fact]
    public void NamedDelegates_CannotCollideWithOtherTypeDeclarations()
    {
        var unit = Parse("""
            namespace NamedDelegateTests
            {
                class Handler { }
                delegate void Handler();
            }
            """);

        var errors = Checker.Check(unit).Where(d => d.Severity == "error").ToArray();
        Assert.Contains(errors, error => error.Message.Contains("declared more than once"));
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


public sealed class NameOfTests
{
    [Fact]
    public void NameOf_FoldsIdentifiersAndMembersToStringLiterals()
    {
        var unit = Parse("""
            namespace NameOfTests
            {
                public class Unit
                {
                    int Life;
                    void TakeDamage(int amount) { }
                    static void Reset() { }
                }

                void Heal(Unit unit) { }

                void OnStart()
                {
                    Unit unit = new Unit();
                    string typeName = nameof(Unit);
                    string fieldName = nameof(Unit.Life);
                    string methodName = nameof(Unit.TakeDamage);
                    string staticMethodName = nameof(Unit.Reset);
                    string instanceFieldName = nameof(unit.Life);
                    string functionName = nameof(Heal);
                    string qualifiedTypeName = nameof(NameOfTests.Unit);
                }
            }
            """);

        var errors = Checker.Check(unit).Where(d => d.Severity == "error").ToArray();
        Assert.Empty(errors);

        var lua = new Codegen().Emit(unit);
        Assert.Contains("typeName = \"Unit\"", lua);
        Assert.Contains("fieldName = \"Life\"", lua);
        Assert.Contains("methodName = \"TakeDamage\"", lua);
        Assert.Contains("staticMethodName = \"Reset\"", lua);
        Assert.Contains("instanceFieldName = \"Life\"", lua);
        Assert.Contains("functionName = \"Heal\"", lua);
        Assert.Contains("qualifiedTypeName = \"Unit\"", lua);
        Assert.DoesNotContain("nameof(", lua);
    }

    [Fact]
    public void NameOf_RejectsUnknownMembersAndArbitraryExpressions()
    {
        var unit = Parse("""
            namespace NameOfTests
            {
                public class Unit
                {
                    int Life;
                }

                void OnStart()
                {
                    Unit unit = new Unit();
                    string missing = nameof(unit.Missing);
                    string expression = nameof(unit.Life + 1);
                }
            }
            """);

        var errors = Checker.Check(unit).Where(d => d.Severity == "error").ToArray();
        Assert.Contains(errors, d => d.Message.Contains("nameof: тип"));
        Assert.Contains(errors, d => d.Message.Contains("nameof принимает только имя символа"));
    }

    [Fact]
    public void NameOf_ResolvesQualifiedGlobalsEnumsAndOverloadedFunctionsFromImports()
    {
        var data = Parse("""
            namespace Data
            {
                int GlobalValue;
                enum State { Ready = 1, Finished = 2 }

                void Find(int value) { }
                void Find(string value) { }
            }
            """);
        var consumer = Parse("""
            namespace NameOfConsumer
            {
                using Data;

                void OnStart()
                {
                    string globalName = nameof(Data.GlobalValue);
                    string enumName = nameof(Data.State);
                    string enumMemberName = nameof(Data.State.Ready);
                    string overloadedFunctionName = nameof(Data.Find);
                }
            }
            """);

        var errors = Checker.Check(consumer, imports: [data])
            .Where(d => d.Severity == "error").ToArray();
        Assert.Empty(errors);

        var lua = new Codegen().Emit(consumer);
        Assert.Contains("globalName = \"GlobalValue\"", lua);
        Assert.Contains("enumName = \"State\"", lua);
        Assert.Contains("enumMemberName = \"Ready\"", lua);
        Assert.Contains("overloadedFunctionName = \"Find\"", lua);
    }

    [Fact]
    public void NameOf_ResolvesInheritedInstanceAndStaticMembers()
    {
        var unit = Parse("""
            namespace NameOfInheritance
            {
                class Base
                {
                    int Life;
                    void TakeDamage() { }
                    static void Reset() { }
                }

                class Derived : Base { }

                void OnStart()
                {
                    Derived unit = new Derived();
                    string inheritedField = nameof(unit.Life);
                    string inheritedMethod = nameof(unit.TakeDamage);
                    string inheritedStaticMethod = nameof(Derived.Reset);
                }
            }
            """);

        var errors = Checker.Check(unit).Where(d => d.Severity == "error").ToArray();
        Assert.Empty(errors);

        var lua = new Codegen().Emit(unit);
        Assert.Contains("inheritedField = \"Life\"", lua);
        Assert.Contains("inheritedMethod = \"TakeDamage\"", lua);
        Assert.Contains("inheritedStaticMethod = \"Reset\"", lua);
    }

    private static NsUnit Parse(string source) =>
        new Parser(new Lexer(source).Lex()).ParseNamespace();
}

public sealed class NamespaceTypeIdentityTests
{
    private static NsUnit Parse(string source) =>
        new Parser(new Lexer(source).Lex()).ParseNamespace();

    [Fact]
    public void SameNamedTypes_FromDifferentNamespaces_KeepDistinctIdentity()
    {
        var first = Parse("""
            namespace First
            {
                public class Unit
                {
                    int FirstValue;
                    void FirstMethod() { }
                }

                public class Base
                {
                    int BaseValue;
                }
            }
            """);
        var second = Parse("""
            namespace Second
            {
                public class Unit
                {
                    string SecondValue;
                    void SecondMethod() { }
                }
            }
            """);
        var consumer = Parse("""
            namespace Consumer
            {
                void OnStart()
                {
                    First.Unit first = new First.Unit();
                    Second.Unit second = new Second.Unit();
                    First.Base baseValue = new First.Base();
                    int firstValue = first.FirstValue;
                    string secondValue = second.SecondValue;
                }
            }
            """);

        var errors = Checker.Check(consumer, imports: [first, second])
            .Where(d => d.Severity == "error").ToArray();
        Assert.Empty(errors);

        var lua = new Codegen().Emit(consumer, imports: [first, second]);
        Assert.Contains("__jasssharp_type_5_First_4_Unit", lua);
        Assert.Contains("__jasssharp_type_6_Second_4_Unit", lua);
    }

    [Fact]
    public void InheritanceAcrossNamespaces_ResolvesQualifiedBaseIdentity()
    {
        var baseUnit = Parse("""
            namespace Domain.Core
            {
                public class Entity
                {
                    int Id;
                    void Save() { }
                }
            }
            """);
        var derivedUnit = Parse("""
            namespace Domain.Game
            {
                public class Player : Domain.Core.Entity
                {
                    string Name;
                }

                void OnStart()
                {
                    Player player = new Player();
                    int id = player.Id;
                    player.Save();
                }
            }
            """);

        var errors = Checker.Check(derivedUnit, imports: [baseUnit])
            .Where(d => d.Severity == "error").ToArray();
        Assert.Empty(errors);

        var lua = new Codegen().Emit(derivedUnit, imports: [baseUnit]);
        Assert.Contains("__jasssharp_type_11_Domain_Core_6_Entity", lua);
        Assert.Contains("__jasssharp_type_11_Domain_Game_6_Player", lua);
    }

    [Fact]
    public void SameNamedImportedTypes_RequireQualificationWhenAmbiguous()
    {
        var first = Parse("""
            namespace First
            {
                public class Unit { }
            }
            """);
        var second = Parse("""
            namespace Second
            {
                public class Unit { }
            }
            """);
        var consumer = Parse("""
            namespace Consumer
            {
                using First;
                using Second;

                void OnStart()
                {
                    Unit ambiguous = new Unit();
                }
            }
            """);

        var errors = Checker.Check(consumer, imports: [first, second])
            .Where(d => d.Severity == "error").ToArray();
        Assert.NotEmpty(errors);
        Assert.Contains(errors, d => d.Message.Contains("ambiguous", StringComparison.OrdinalIgnoreCase) ||
                                     d.Message.Contains("неоднознач", StringComparison.OrdinalIgnoreCase));
    }
}

public sealed class MethodGroupTests
{
    [Fact]
    public void MethodGroups_ConvertGlobalStaticAndInstanceMethodsToCallbacks()
    {
        var unit = new Parser(new Lexer("""
            namespace MethodGroupTests
            {
                public class Unit
                {
                    void ApplyDamage(int amount) { }
                    static void Reset(int amount) { }

                    void BindOwn()
                    {
                        Action<int> ownCallback = ApplyDamage;
                    }
                }

                void Heal(int amount) { }

                void OnStart()
                {
                    Unit unit = new Unit();
                    Action<int> globalCallback = Heal;
                    Action<int> staticCallback = Unit.Reset;
                    Action<int> instanceCallback = unit.ApplyDamage;
                    globalCallback(1);
                    staticCallback(2);
                    instanceCallback(3);
                }
            }
            """).Lex()).ParseNamespace();

        var errors = Checker.Check(unit).Where(d => d.Severity == "error").ToArray();
        Assert.Empty(errors);

        var lua = new Codegen().Emit(unit);
        Assert.Contains("globalCallback = Heal", lua);
        Assert.Contains("staticCallback = ", lua);
        Assert.Contains("__delegateReceiver:ApplyDamage(__delegateArg1)", lua);
        Assert.Contains("__jasssharp_bind(self, \"ApplyDamage\"", lua);
        Assert.Contains("instanceCallback(3)", lua);
    }

    [Fact]
    public void MethodGroups_RespectLocalShadowing()
    {
        var unit = new Parser(new Lexer("""
            namespace MethodGroupTests
            {
                void Heal(int amount) { }
                void Other(int amount) { }

                void OnStart()
                {
                    Action<int> Heal = Other;
                    Action<int> callback = Heal;
                    callback(1);
                }
            }
            """).Lex()).ParseNamespace();

        var errors = Checker.Check(unit).Where(d => d.Severity == "error").ToArray();
        Assert.Empty(errors);

        var lua = new Codegen().Emit(unit);
        Assert.Contains("callback = Heal", lua);
    }

    [Fact]
    public void MethodGroups_RejectStaticMethodThroughInstance()
    {
        var unit = new Parser(new Lexer("""
            namespace MethodGroupTests
            {
                public class Unit
                {
                    static void Reset(int amount) { }
                }

                void OnStart()
                {
                    Unit unit = new Unit();
                    Action<int> callback = unit.Reset;
                }
            }
            """).Lex()).ParseNamespace();

        var errors = Checker.Check(unit).Where(d => d.Severity == "error").ToArray();
        Assert.Contains(errors, diagnostic => diagnostic.Message.Contains(
            "must be referenced through its declaring type", StringComparison.Ordinal));
    }

    [Fact]
    public void MethodGroups_RejectIncompatibleSignatures()
    {
        var unit = new Parser(new Lexer("""
            namespace MethodGroupTests
            {
                void Heal(string amount) { }

                void OnStart()
                {
                    Action<int> callback = Heal;
                }
            }
            """).Lex()).ParseNamespace();

        var errors = Checker.Check(unit).Where(d => d.Severity == "error").ToArray();
        Assert.Contains(errors, d => d.Message.Contains("method group Heal: параметр 1"));
    }
}


public sealed class GenericFuncZeroParameterTests
{
    [Fact]
    public void FuncOfResultType_AcceptsZeroParameterLambdaAndInvocation()
    {
        var unit = Parse("""
            namespace GenericFuncZeroParameterTests
            {
                void OnStart()
                {
                    Func<int> getValue = () =>
                    {
                        return 42;
                    };
                    var result = getValue();
                }
            }
            """);

        var errors = Checker.Check(unit).Where(d => d.Severity == "error").ToArray();
        Assert.Empty(errors);

        var lua = new Codegen().Emit(unit);
        Assert.Contains("function()", lua);
        Assert.Contains("getValue()", lua);
    }

    [Fact]
    public void FuncOfResultType_RequiresReturnValue()
    {
        var unit = Parse("""
            namespace GenericFuncZeroParameterTests
            {
                void OnStart()
                {
                    Func<int> getValue = () => { };
                }
            }
            """);

        var errors = Checker.Check(unit).Where(d => d.Severity == "error").ToArray();
        Assert.Contains(errors, error => error.Message.Contains("должна возвращать значение типа int"));
    }

    [Fact]
    public void SameNamedDelegates_FromDifferentNamespaces_KeepDistinctSignatures()
    {
        var first = Parse("""
            namespace First
            {
                delegate int Handler(int value);
            }
            """);
        var second = Parse("""
            namespace Second
            {
                delegate string Handler(string value);
            }
            """);
        var consumer = Parse("""
            namespace Consumer
            {
                void OnStart()
                {
                    First.Handler first = (int value) =>
                    {
                        return value + 1;
                    };
                    Second.Handler second = (string value) =>
                    {
                        return value + "!";
                    };
                    int number = first(1);
                    string text = second("unit");
                }
            }
            """);

        var errors = Checker.Check(consumer, imports: [first, second])
            .Where(d => d.Severity == "error").ToArray();
        Assert.Empty(errors);

        var lua = new Codegen().Emit(consumer, imports: [first, second]);
        Assert.Contains("first(1)", lua);
        Assert.Contains("second(\"unit\")", lua);
    }

    [Fact]
    public void SameNamedImportedDelegates_RequireQualificationWhenAmbiguous()
    {
        var first = Parse("""
            namespace First
            {
                delegate int Handler(int value);
            }
            """);
        var second = Parse("""
            namespace Second
            {
                delegate string Handler(string value);
            }
            """);
        var consumer = Parse("""
            namespace Consumer
            {
                using First;
                using Second;

                void OnStart()
                {
                    Handler callback = (int value) =>
                    {
                        return value;
                    };
                }
            }
            """);

        var errors = Checker.Check(consumer, imports: [first, second])
            .Where(d => d.Severity == "error").ToArray();
        Assert.NotEmpty(errors);
    }

    private static NsUnit Parse(string source) =>
        new Parser(new Lexer(source).Lex()).ParseNamespace();
}


public sealed class NamedDelegateCodegenInferenceTests
{
    [Fact]
    public void NamedDelegateReturningGenericCollection_InfersCallAndMemberTypes()
    {
        var unit = Parse("""
            namespace NamedDelegateCodegenInferenceTests
            {
                delegate List<int> CollectionFactory();

                List<int> CreateItems()
                {
                    List<int> items = new List<int>();
                    items.Add(7);
                    return items;
                }

                void OnStart()
                {
                    CollectionFactory factory = CreateItems;
                    var items = factory();
                    int count = items.Count;
                }
            }
            """);

        var errors = Checker.Check(unit).Where(d => d.Severity == "error").ToArray();
        Assert.Empty(errors);

        var lua = new Codegen().Emit(unit);
        Assert.Contains("local items = factory()", lua);
        Assert.Contains("local count =", lua);
    }

    private static NsUnit Parse(string source) =>
        new Parser(new Lexer(source).Lex()).ParseNamespace();
}


public sealed class InterfaceMethodGroupTests
{
    [Fact]
    public void InterfaceMethodGroup_BindsReceiverAndInfersCallbackResult()
    {
        var unit = Parse("""
            namespace InterfaceMethodGroupTests
            {
                interface ITransformer
                {
                    int Transform(int value);
                }

                class Transformer : ITransformer
                {
                    int Transform(int value)
                    {
                        return value + 1;
                    }
                }

                void OnStart()
                {
                    ITransformer transformer = new Transformer();
                    Func<int, int> transform = transformer.Transform;
                    var result = transform(41);
                }
            }
            """);

        var errors = Checker.Check(unit).Where(d => d.Severity == "error").ToArray();
        Assert.Empty(errors);

        var lua = new Codegen().Emit(unit);
        Assert.Contains("__delegateReceiver:Transform(__delegateArg1)", lua);
        Assert.Contains("local result = transform(41)", lua);
    }

    private static NsUnit Parse(string source) =>
        new Parser(new Lexer(source).Lex()).ParseNamespace();
}
