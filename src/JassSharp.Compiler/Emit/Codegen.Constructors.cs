using JassSharp.Syntax;

namespace JassSharp.Emit;

public sealed partial class Codegen
{
    private static string ConstructorSuffix(int index) => index == 0 ? "" : "__" + index;

    private void EmitConstructor(ClassDecl cls, FnDecl? constructor, int index)
    {
        var parameters = constructor?.Params ?? [];
        _locals = parameters.ToDictionary(p => p.Name, p => ResolveQualifiedTypeIdentity(p.Type, _namespaceName), StringComparer.Ordinal);
        string names = string.Join(", ", parameters.Select(p => p.Name));
        string tail = parameters.Count == 0 ? "" : ", " + names;
        string suffix = ConstructorSuffix(index);
        Line($"function {cls.Name}.__init{suffix}(self{tail})");
        _indent++;
        var init = constructor?.Initializer;
        string? target = init?.IsThis == true ? _classLuaSymbol : _classBaseStableSymbols.GetValueOrDefault(_classIdentity!);
        if (target is not null)
        {
            int targetIndex = constructor is null ? 0 : _unit.Initializers.GetValueOrDefault(constructor);
            string arguments = init is { Arguments.Count: > 0 } ? ", " + string.Join(", ", init.Arguments.Select(EmitExpr)) : "";
            Line($"{target}.__init{ConstructorSuffix(targetIndex)}(self{arguments})");
        }
        // Only the terminal constructor in a this(...) chain initializes fields.
        if (init?.IsThis != true) EmitFieldInitializers(cls);
        if (constructor is not null)
            EmitStmts(constructor.Body.Where(statement => statement is not ReturnStmt).ToList());
        _indent--;
        Line("end");

        Line($"function {cls.Name}.new{suffix}({names})");
        _indent++;
        Line($"local self = setmetatable({{}}, {_classLuaSymbol})");
        Line($"{_classLuaSymbol}.__init{suffix}(self{tail})");
        Line("return self");
        _indent--;
        Line("end");
    }

    private void EmitFieldInitializers(ClassDecl cls)
    {
        foreach (var field in cls.Fields.Where(field => field.IsEvent))
            Line($"self.{field.Name} = __jasssharp_event()");
        foreach (var field in cls.Fields.Where(field => field.Property is { Getter: null }))
        {
            string? initial = field.Type switch
            {
                "int" => "0", "float" => "0.0", "bool" => "false", "string" => "\"\"", _ => null
            };
            if (initial is not null) Line($"self.{field.Name} = {initial}");
        }
        foreach (var field in cls.Fields.Where(field => field.IsArray && field.Property?.Getter is null))
            Line($"self.{field.Name} = {{}}");
    }
}
