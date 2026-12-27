using JassSharp.Syntax;

namespace JassSharp.Emit;

public sealed partial class Codegen
{
    private readonly Dictionary<string, ClassDecl> _structs = new(StringComparer.Ordinal);
    private readonly Dictionary<MemberExpr, string> _scalarReads = new(ReferenceEqualityComparer.Instance);
    private int _structLocal;

    private void EmitValueEquality(ClassDecl cls)
    {
        // Computed properties can run user code and do not participate in equality.
        var tests = cls.Fields.Where(f => f.Property?.Getter is null)
            .Select(f => $"a.{f.Name} == b.{f.Name}").Prepend("getmetatable(a) == getmetatable(b)");
        Line($"function {cls.Name}.__eq(a, b)");
        _indent++;
        Line("return " + string.Join(" and ", tests));
        _indent--;
        Line("end");
    }

    // Only replace an initialization that consists solely of copying each
    // constructor parameter to a stored field. Never skip arbitrary constructor code.
    private bool TryGetComponents(NewExpr creation, out Dictionary<string, int> fields)
    {
        fields = new(StringComparer.Ordinal);
        if (!_unit.Targets.TryGetValue(creation, out var target) ||
            !_structs.TryGetValue(target.Owner, out var cls) ||
            target.Method is not { Initializer: null } ctor ||
            ctor.Params.Count is 0 or > 8 || ctor.Params.Count != creation.Args.Count ||
            ctor.Body.Count != ctor.Params.Count ||
            cls.Fields.Count(f => f.Property?.Getter is null) != ctor.Params.Count) return false;

        foreach (var statement in ctor.Body)
        {
            if (statement is not AssignStmt { Value: NameExpr value } assignment) return false;
            string? name = assignment.Target switch
            {
                MemberExpr { Object: ThisExpr } member => member.Name,
                NameExpr id when !ctor.Params.Any(p => p.Name == id.Name) => id.Name,
                _ => null
            };
            int index = ctor.Params.FindIndex(p => p.Name == value.Name);
            if (name is null || index < 0 ||
                !cls.Fields.Any(f => f.Name == name && f.Property?.Getter is null && !f.IsArray) ||
                !fields.TryAdd(name, index)) return false;
        }
        return true;
    }

    // Eliminate a local table only when every remaining use is a field read in
    // straight-line code. Returning, capturing or passing the whole value escapes.
    private bool TryEmitStructLocal(List<Stmt> statements, int start, VarStmt variable, NewExpr creation)
    {
        if (variable.IsConstexpr || !TryGetComponents(creation, out var fields)) return false;
        // Reserve room for later declarations and Lua's implicit loop locals.
        if (_locals.Count + fields.Count + statements.Count - start > 180) return false;
        if (variable.Type != "var" && ResolveQualifiedTypeIdentity(variable.Type, _namespaceName) !=
            ResolveQualifiedTypeIdentity(_unit.CreationType(creation), _namespaceName)) return false;
        var reads = new List<MemberExpr>();
        const string prefix = "__jasssharp_component_";
        bool Safe(Expr expression)
        {
            switch (expression)
            {
                case MemberExpr { Object: NameExpr id } member when id.Name == variable.Name:
                    if (!fields.ContainsKey(member.Name)) return false;
                    reads.Add(member);
                    return true;
                case NameExpr id: return id.Name != variable.Name && !id.Name.StartsWith(prefix, StringComparison.Ordinal);
                case NumExpr or StrExpr or RawExpr or BoolExpr or NullExpr or ThisExpr: return true;
                case BinaryExpr b: return Safe(b.Left) && Safe(b.Right);
                case UnaryExpr u: return Safe(u.Inner);
                case MemberExpr m: return Safe(m.Object);
                case CallExpr { Callee: MemberExpr { Object: NameExpr owner } } when owner.Name == variable.Name:
                    return false;
                case CallExpr c: return Safe(c.Callee) && c.Args.All(Safe);
                case NewExpr n:
                    return n.Args.All(Safe) && n.Initializers.All(m => Safe(m.Value)) &&
                        n.Elements.All(e => (e.Key is null || Safe(e.Key)) && Safe(e.Value));
                case IndexExpr ix: return Safe(ix.Object) && Safe(ix.Index);
                default: return false;
            }
        }

        for (int i = start + 1; i < statements.Count; i++)
        {
            switch (statements[i])
            {
                case VarStmt { Init: { } init } v when v.Name != variable.Name &&
                    !v.Name.StartsWith(prefix, StringComparison.Ordinal) && Safe(init):
                case ReturnStmt { Expr: { } result } when Safe(result):
                    break;
                default: return false;
            }
        }
        if (reads.Count == 0) return false;

        // A single Lua assignment evaluates even unused arguments once, in call
        // order. It also takes one result per argument, just like fixed parameters.
        string tag = prefix + ++_structLocal + "_";
        string[] names = Enumerable.Range(0, creation.Args.Count).Select(i => tag + i).ToArray();
        if (names.Any(_locals.ContainsKey)) return false;
        string arguments = string.Join(", ", creation.Args.Select(EmitExpr));
        Line($"local {string.Join(", ", names)} = {arguments}");
        _locals[variable.Name] = ResolveQualifiedTypeIdentity(_unit.CreationType(creation), _namespaceName);
        // Include generated names in the budget for subsequent replacements.
        foreach (var name in names) _locals[name] = "?";
        foreach (var read in reads) _scalarReads[read] = names[fields[read.Name]];
        return true;
    }
}
