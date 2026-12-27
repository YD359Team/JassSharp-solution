using JassSharp.Syntax;
using static JassSharp.Syntax.GenericTypes;

namespace JassSharp;

public static partial class Checker
{
    private sealed partial class Analyzer
    {
        private bool _inInitializer;
        private readonly HashSet<Expr> _checkedCalls = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<(string Type, string Name), List<BoundMember>> _groups = [];
        private readonly HashSet<string> _overloadNames = new(StringComparer.Ordinal);

        private string ParameterKey(FnDecl method)
        {
            var ns = _declarationNamespaces.GetValueOrDefault(method, _unit.Name);
            return string.Join(",", method.Params.Select(p => ResolveQualifiedUserType(p.Type, ns)));
        }

        // Build slots from base to derived. Overrides reuse the inherited name, so
        // the normal Lua metatable lookup preserves virtual dispatch.
        private List<BoundMember> MethodsFor(string type, string name)
        {
            if (_groups.TryGetValue((type, name), out var cached)) return cached;
            List<BoundMember> methods = [];
            var lineage = new Stack<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (string? owner = Definition(type); owner is not null && seen.Add(owner); owner = _classBaseTypes.GetValueOrDefault(owner))
                if (_classDeclarations.ContainsKey(owner)) lineage.Push(owner);

            while (lineage.TryPop(out var owner))
            {
                var cls = _classDeclarations[owner];
                var closed = owner == Definition(type) ? _generics.Lookup(type) : null;
                string ns = _classNamespaces[owner];
                var indices = Enumerable.Range(0, cls.Methods.Count)
                    .Where(i => cls.Methods[i].Name == name && cls.Methods[i].Operator is null);
                if (methods.Count == 0 && cls.Methods.Count(m => m.Name == name) > 1)
                {
                    var contracts = GetImplementedInterfaces(owner).SelectMany(GetInterfaceMethods)
                        .Where(m => m.Name == name).Select(GetMethodSignature).ToHashSet(StringComparer.Ordinal);
                    indices = indices.OrderByDescending(i => contracts.Contains(GetMethodSignature(cls.Methods[i])));
                }
                foreach (int i in indices)
                {
                    var original = cls.Methods[i];
                    var method = closed?.Methods[i] ?? original;
                    _declarationNamespaces[method] = ns;
                    int slot = methods.FindIndex(m => m.Owner != owner && ParameterKey(m.Method) == ParameterKey(original));
                    if (slot < 0) slot = methods.Count;
                    string luaName = slot == 0 ? name : $"__jasssharp_overload_{slot}_{name}";
                    var bound = new BoundMember(owner, method, luaName, ResolveQualifiedUserType(method.ReturnType, ns));
                    if (slot == methods.Count) methods.Add(bound);
                    else methods[slot] = bound;
                }
            }
            return _groups[(type, name)] = methods;
        }

        private void ValidateOverloads(string identity, ClassDecl cls)
        {
            foreach (var duplicate in cls.Constructors.GroupBy(ParameterKey).Where(g => g.Count() > 1))
                Add(1, 1, "error", $"duplicate constructor {cls.Name}({duplicate.Key})");
            foreach (var group in cls.Methods.Where(m => m.Operator is null).GroupBy(m => m.Name))
            {
                foreach (var duplicate in group.GroupBy(ParameterKey).Where(g => g.Count() > 1))
                    Add(1, 1, "error", $"class {cls.Name} declares duplicate method {group.Key}({duplicate.Key})");
                var methods = MethodsFor(identity, group.Key);
                if (methods.Count > 1) _overloadNames.Add(group.Key);
                foreach (var entry in methods.Where(m => m.Owner == identity))
                {
                    _unit.MethodNames[entry.Method] = entry.LuaName;
                    if (_classBaseTypes.GetValueOrDefault(identity) is not { } parent) continue;
                    var inherited = MethodsFor(parent, group.Key).FirstOrDefault(m => m.LuaName == entry.LuaName);
                    if (inherited is not null && GetMethodSignature(inherited.Method) != GetMethodSignature(entry.Method))
                        Add(1, 1, "error", $"method {cls.Name}.{group.Key} hides an inherited method with an incompatible signature");
                }
            }
        }

        private static bool Better(int[] a, int[] b)
        {
            bool better = false;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] > b[i]) return false;
                better |= a[i] < b[i];
            }
            return better;
        }

        private int Choose(string name, IReadOnlyList<FnDecl> methods, IReadOnlyList<string?> types,
            IReadOnlyList<Expr>? args, int line, int col, string? expectedResult = null)
        {
            var viable = new List<(int Index, int[] Costs)>();
            for (int i = 0; i < methods.Count; i++)
            {
                var method = methods[i];
                if (method.Params.Count != types.Count) continue;
                string ns = _declarationNamespaces.GetValueOrDefault(method, _unit.Name);
                if (expectedResult is not null && !IsCompatible(ResolveQualifiedUserType(method.ReturnType, ns), expectedResult))
                    continue;
                var costs = new int[types.Count];
                bool valid = true;
                for (int j = 0; j < types.Count; j++)
                {
                    string expected = ResolveQualifiedUserType(method.Params[j].Type, ns);
                    if (args?[j] is NewExpr { Type.Length: 0 } creation)
                    {
                        if (!CanTargetNew(expected, creation)) { valid = false; break; }
                    }
                    else if (args?[j] is LambdaExpr lambda)
                    {
                        if (!TryGetCallableSignature(expected, out var parameters, out _) ||
                            parameters.Count != lambda.Params.Count ||
                            lambda.Params.Where((p, index) => p.Type.Length > 0 &&
                                ResolveQualifiedUserType(p.Type) != ResolveQualifiedUserType(parameters[index])).Any())
                            valid = false;
                    }
                    else if (types[j] is { } actual)
                    {
                        if (!IsCompatible(actual, expected)) { valid = false; break; }
                        costs[j] = ResolveQualifiedUserType(actual) == expected ? 0 : 1;
                    }
                }
                if (valid) viable.Add((i, costs));
            }
            var best = viable.Where(a => !viable.Any(b => Better(b.Costs, a.Costs))).ToList();
            if (best.Count == 1) return best[0].Index;
            string reason = best.Count == 0 ? "нет подходящей перегрузки" : "неоднозначная перегрузка";
            Add(line, col, "error", $"{reason} {name}({string.Join(", ", types.Select(t => t ?? "?"))})");
            return -1;
        }

        private string?[] ArgumentTypes(IReadOnlyList<Expr> args)
        {
            // Bind nested calls first, so overload selection sees their actual return types.
            foreach (var arg in args)
                if (arg is CallExpr or NewExpr { Type.Length: > 0 } or MemberExpr or BinaryExpr or IndexExpr or UnaryExpr)
                    CheckExpression(arg);
            return args.Select(InferType).ToArray();
        }

        private bool BindOverload(Expr callee, CallExpr? call, List<string>? parameters = null, string? result = null)
        {
            string? type;
            string name;
            bool? isStatic;
            if (callee is NameExpr id && _overloadNames.Contains(id.Name) && !TryLookup(id.Name, out _))
            {
                type = _currentClass;
                name = id.Name;
                isStatic = _currentMethodIsStatic || _inInitializer ? true : null;
            }
            else if (callee is MemberExpr member && _overloadNames.Contains(member.Name))
            {
                name = member.Name;
                if (member.Object is CallExpr or NewExpr) CheckExpression(member.Object);
                type = InferType(member.Object);
                isStatic = type is null;
                if (type is null && TryGetQualifiedName(member.Object, out var owner))
                    type = ResolveQualifiedUserType(owner);
            }
            else return false;
            if (type is null) return false;
            var group = MethodsFor(type, name);
            if (group.Count < 2) return false;
            if (callee is MemberExpr receiver && isStatic == false)
                CheckExpression(receiver.Object);
            var variants = group.Where(m => isStatic is null || m.Method.IsStatic == isStatic).ToArray();
            var types = call is null ? parameters!.Cast<string?>().ToArray() : ArgumentTypes(call.Args);
            int index = Choose(name, variants.Select(m => m.Method).ToArray(), types, call?.Args, callee.Line, callee.Col, result);
            if (index < 0) return true;
            var target = variants[index];
            _unit.Targets[call is null ? callee : call] = target;
            if (call is not null) CheckMethodArguments(callee, call.Args, target.Method);
            return true;
        }

        private int SelectConstructor(string type, ClassDecl cls, List<Expr> args, Expr location)
        {
            var constructors = cls.Constructors.ToArray();
            if (constructors.Length == 0)
            {
                CheckArguments(location, args, []);
                return 0;
            }
            foreach (var ctor in constructors) _declarationNamespaces[ctor] = _classNamespaces[Definition(type)];
            int index = constructors.Length == 1 ? 0 :
                Choose(cls.Name, constructors, ArgumentTypes(args), args, location.Line, location.Col);
            if (index < 0) return -1;
            var selected = constructors[index];
            CheckMethodArguments(location, args, selected);
            if (location is NewExpr creation)
                _unit.Targets[creation] = new BoundMember(type, selected, index == 0 ? "new" : $"new__{index}", type);
            return index;
        }

        private void CheckInitializer(FnDecl ctor, ConstructorInitializer initializer)
        {
            string? owner = initializer.IsThis ? _currentClass : _classBaseTypes.GetValueOrDefault(_currentClass!);
            if (owner is null)
            {
                Add(initializer.Line, initializer.Col, "error", "base(...) требует базовый класс");
                return;
            }
            _inInitializer = true;
            var location = new NameExpr(initializer.IsThis ? "this" : "base", initializer.Line, initializer.Col);
            _unit.Initializers[ctor] = SelectConstructor(owner, _classDeclarations[owner], initializer.Arguments, location);
            _inInitializer = false;
        }

        private void CheckConstructorCycles(ClassDecl cls)
        {
            var constructors = cls.Constructors.ToArray();
            foreach (var ctor in constructors)
            {
                var visited = new HashSet<FnDecl>(ReferenceEqualityComparer.Instance);
                var current = ctor;
                while (current.Initializer is { IsThis: true } init && _unit.Initializers.TryGetValue(current, out int index) && index >= 0)
                {
                    if (!visited.Add(current))
                    {
                        Add(init.Line, init.Col, "error", $"цикл вызовов this(...) в {cls.Name}");
                        return;
                    }
                    current = constructors[index];
                }
            }
        }
    }
}
