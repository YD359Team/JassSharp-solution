using JassSharp.Syntax;

namespace JassSharp;

public static partial class Checker
{
    private sealed partial class Analyzer
    {
        private readonly Dictionary<string, HashSet<string>> _extensionOwners = new(StringComparer.Ordinal);

        // Only reached after ordinary methods, collection operations and game natives.
        // Match the receiver exactly like the first argument of an explicit static call.
        private bool BindExtension(CallExpr call, MemberExpr member, string receiverType)
        {
            if (!_extensionOwners.TryGetValue(member.Name, out var owners) ||
                receiverType == "null" || HasMember(receiverType, member.Name) ||
                member.Name == "ToString" && call.Args.Count == 0) return false;

            var candidates = owners.SelectMany(owner => MethodsFor(owner, member.Name)
                    .Where(m => m.Owner == owner && m.Method.IsExtension && m.Method.IsStatic &&
                        IsCompatible(receiverType, ResolveQualifiedUserType(m.Method.Params[0].Type, _classNamespaces[owner]))))
                .ToArray();
            if (candidates.Length == 0) return false;

            List<Expr> arguments = [member.Object, .. call.Args];
            var types = ArgumentTypes(arguments);
            int index = Choose(member.Name, candidates.Select(m => m.Method).ToArray(),
                types, arguments, member.Line, member.Col);
            if (index < 0) return true;

            var selected = candidates[index] with { ExtensionCall = true };
            _unit.Targets[call] = selected;
            var ns = _classNamespaces[selected.Owner];
            CheckArguments(member, call.Args, selected.Method.Params.Skip(1)
                .Select(p => ResolveQualifiedUserType(p.Type, ns)).ToArray());
            if (selected.Method.IsConstexpr) _constants.TryFold(call, selected.Method);
            return true;
        }
    }
}
