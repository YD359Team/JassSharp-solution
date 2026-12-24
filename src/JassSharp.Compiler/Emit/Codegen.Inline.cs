using JassSharp.Syntax;

namespace JassSharp.Emit;

public sealed partial class Codegen
{
    // Keep the callable definition for Lua hosts and delegates. At the call site
    // substitute only local numeric values and literals, which can be read more
    // than once, skipped or reordered without changing observable behavior.
    private string? InlineArithmetic(CallExpr call)
    {
        if (call.Callee is not NameExpr id || !_inlineMethods.TryGetValue(id.Name, out var fn) ||
            _unit.Targets.ContainsKey(call) || _locals.ContainsKey(id.Name) ||
            _methodNamespaces.GetValueOrDefault(fn) != _namespaceName ||
            _classIdentity is not null && (ShouldEmitCurrentField(id.Name) || FindClassMethod(_classIdentity, id.Name) is not null) ||
            fn.Attributes?.Contains("Trace") == true || fn.ReturnType is not ("int" or "float") ||
            fn.Params.Count != call.Args.Count || fn.Body is not [ReturnStmt { Expr: { } body }])
            return null;

        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = 0; i < call.Args.Count; i++)
        {
            if (fn.Params[i].Type is not ("int" or "float")) return null;
            var value = _unit.Folded.GetValueOrDefault(call.Args[i], call.Args[i]) switch
            {
                NumExpr number => EmitNumber(number.Text),
                NameExpr local when _locals.GetValueOrDefault(local.Name) is "int" or "float" => local.Name,
                _ => null
            };
            if (value is null) return null;
            values[fn.Params[i].Name] = value;
        }

        // Bound code growth even for explicitly annotated large expressions.
        int remaining = 15;
        string? Expand(Expr expr)
        {
            if (--remaining < 0) return null;
            return expr switch
            {
                NumExpr number => EmitNumber(number.Text),
                NameExpr parameter => values.GetValueOrDefault(parameter.Name),
                BinaryExpr { Op: "+" or "-" or "*" or "/" or "%" } b
                    when Expand(b.Left) is { } left && Expand(b.Right) is { } right =>
                    $"({left} {b.Op} {right})",
                _ => null
            };
        }
        return Expand(body);
    }
}
