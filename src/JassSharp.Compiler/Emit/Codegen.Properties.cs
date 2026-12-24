using JassSharp.Syntax;

namespace JassSharp.Emit;

public sealed partial class Codegen
{
    private readonly HashSet<string> _customProperties = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<FieldDecl>> _interfaceProperties = new(StringComparer.Ordinal);

    private bool HasAccessors(string? type)
    {
        var visited = new HashSet<string>(StringComparer.Ordinal);
        while (type is not null && visited.Add(type))
        {
            if (_customProperties.Contains(type)) return true;
            type = _classBaseIdentities.GetValueOrDefault(type);
        }
        return false;
    }

    // Only classes with computed properties need a dispatch function. Auto-properties
    // use ordinary instance slots, so common reads and writes need no Lua calls.
    private void EmitProperties(ClassDecl cls)
    {
        string? parent = HasAccessors(_classBaseIdentities.GetValueOrDefault(_classIdentity!))
            ? _classBaseStableSymbols[_classIdentity!] : null;
        if (!_customProperties.Contains(_classIdentity!))
        {
            if (parent is not null)
            {
                Line($"{cls.Name}.__index = {parent}.__index");
                Line($"{cls.Name}.__newindex = {parent}.__newindex");
            }
            return;
        }

        Line("do");
        _indent++;
        Line("local __get, __set = {}, {}");
        foreach (var field in cls.Fields)
        {
            if (field.Property is not { Getter: { } getter } property) continue;
            _locals = new(StringComparer.Ordinal);
            Line($"function __get.{field.Name}(self)");
            _indent++;
            EmitStmts(getter);
            _indent--;
            Line("end");
            if (property.Setter is not { } setter) continue;
            _locals = new(StringComparer.Ordinal) { ["value"] = ResolveQualifiedTypeIdentity(field.Type, _namespaceName) };
            Line($"function __set.{field.Name}(self, value)");
            _indent++;
            EmitStmts(setter);
            _indent--;
            Line("end");
        }
        Line($"function {cls.Name}.__index(self, key)");
        _indent++;
        Line("if __get[key] then return __get[key](self) end");
        // The actual class may be derived. Its methods must win over base methods.
        Line(parent is null ? "return getmetatable(self)[key]" : $"return {parent}.__index(self, key)");
        _indent--;
        Line("end");
        Line($"function {cls.Name}.__newindex(self, key, value)");
        _indent++;
        Line("if __set[key] then return __set[key](self, value) end");
        Line("if __get[key] then error('Read-only property: ' .. key, 2) end");
        Line(parent is null ? "rawset(self, key, value)" : $"{parent}.__newindex(self, key, value)");
        _indent--;
        Line("end");
        _indent--;
        Line("end");
    }

    private string? InterfacePropertyType(string type, string name)
    {
        if (!_interfaceProperties.ContainsKey(type)) return null;
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Stack<string>();
        pending.Push(type);
        while (pending.TryPop(out var current))
        {
            if (!visited.Add(current) || !_interfaceProperties.TryGetValue(current, out var fields)) continue;
            string ns = _interfaceNamespaces[current];
            if (fields.FirstOrDefault(field => field.Name == name) is { } property)
                return ResolveQualifiedTypeIdentity(property.Type, ns);
            foreach (var parent in _interfaceBases[current])
                pending.Push(ResolveQualifiedInterfaceIdentity(parent, ns));
        }
        return null;
    }

    private void EmitCompoundMember(MemberExpr target, BinaryExpr operation, string receiverType)
    {
        string temp = "__jasssharp_receiver";
        while (_locals.ContainsKey(temp) || _qualifiedGlobals.ContainsValue(temp) ||
               _methods.ContainsKey(temp) || CurrentFieldType(temp) is not null) temp += "_";
        Line("do");
        _indent++;
        Line($"local {temp} = {EmitExpr(target.Object)}");
        _locals[temp] = receiverType;
        var cached = target with { Object = new NameExpr(temp) };
        EmitAssign(cached, operation with { Left = cached });
        _locals.Remove(temp);
        _indent--;
        Line("end");
    }
}
