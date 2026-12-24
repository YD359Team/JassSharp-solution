namespace JassSharp.Syntax;

internal static class GenericTypes
{
    public static bool IsBuiltin(string name) => name is "List" or "Stack" or "Queue" or "Dictionary"
        or "KeyValuePair" or "Action" or "Func" or "ObservableCollection" or "CollectionChange";

    public static string Definition(string type)
    {
        int open = type.IndexOf('<');
        return open < 0 ? type : type[..open];
    }

    internal static bool TryGetGenericArguments(string type, out string genericName, out List<string> arguments)
    {
        genericName = string.Empty;
        arguments = [];
        int open = type.IndexOf('<');
        if (open <= 0 || !type.EndsWith(">", StringComparison.Ordinal))
            return false;

        genericName = type[..open];
        string content = type[(open + 1)..^1];
        int depth = 0;
        int start = 0;
        for (int i = 0; i < content.Length; i++)
        {
            if (content[i] == '<') depth++;
            else if (content[i] == '>') depth--;
            else if (content[i] == ',' && depth == 0)
            {
                arguments.Add(content[start..i]);
                start = i + 1;
            }
        }
        arguments.Add(content[start..]);
        return arguments.All(argument => argument.Length > 0);
    }

    // Bind signatures only. The checker visits the open body once and Lua shares it
    // between all constructions, including recursive types such as Node<T>.
    public static ClassDecl Bind(ClassDecl declaration, List<string> arguments)
    {
        string Substitute(string type)
        {
            int index = declaration.TypeParameters.IndexOf(type);
            if (index >= 0) return arguments[index];
            if (type.EndsWith("[]", StringComparison.Ordinal)) return Substitute(type[..^2]) + "[]";
            return TryGetGenericArguments(type, out var name, out var nested)
                ? name + "<" + string.Join(",", nested.Select(Substitute)) + ">"
                : type;
        }

        FnDecl BindMethod(FnDecl method) => method with
        {
            ReturnType = Substitute(method.ReturnType),
            Params = method.Params.Select(p => p with { Type = Substitute(p.Type) }).ToList()
        };

        return declaration with
        {
            Fields = declaration.Fields.Select(f => f with { Type = Substitute(f.Type) }).ToList(),
            Methods = declaration.Methods.Select(BindMethod).ToList(),
            AdditionalConstructors = declaration.AdditionalConstructors.Select(BindMethod).ToList(),
            Ctor = declaration.Ctor is { } ctor ? BindMethod(ctor) : null
        };
    }
}

internal sealed class GenericClasses
{
    private readonly Dictionary<string, ClassDecl> _definitions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ClassDecl> _bindings = new(StringComparer.Ordinal);

    public void Register(string identity, ClassDecl declaration)
    {
        if (declaration.TypeParameters.Count != 0) _definitions[identity] = declaration;
    }

    public int Arity(string identity) => _definitions.TryGetValue(identity, out var cls) ? cls.TypeParameters.Count : 0;

    public bool IsParameter(string? identity, string type) => identity is not null &&
        _definitions.TryGetValue(identity, out var declaration) && declaration.TypeParameters.Contains(type);

    public ClassDecl? Lookup(string type)
    {
        if (!type.EndsWith('>')) return null;
        if (_bindings.TryGetValue(type, out var bound)) return bound;
        if (!GenericTypes.TryGetGenericArguments(type, out var name, out var arguments) ||
            !_definitions.TryGetValue(name, out var definition) || arguments.Count != definition.TypeParameters.Count)
            return null;
        return _bindings[type] = GenericTypes.Bind(definition, arguments);
    }
}
