using static JassSharp.Syntax.GenericTypes;
using JassSharp.Runtime;
using JassSharp.Syntax;

namespace JassSharp.Emit;

public sealed partial class Codegen
{
    internal CollectionRuntime Runtime { get; init; } = new();
    private readonly bool _headless;
    private NsUnit _unit = null!;
    private readonly GenericClasses _generics = new();
    private IReadOnlySet<AssignStmt> _subscriptions = null!;
    private bool _needsDelegateCache;
    private bool _needsObservable;
    private IReadOnlyDictionary<LambdaExpr, LambdaExpr> _boundLambdas = null!;
    private List<string> _lines = [];
    private int _indent;
    private int _foreachCounter;
    private int _loopCounter;
    private readonly Stack<(string ContinueLabel, string? BreakFlag)> _loopTargets = new();
    private Dictionary<string, string> _locals = new(StringComparer.Ordinal);
    private string? _className;
    private string? _classIdentity;
    private string? _classLuaSymbol;
    private bool _currentMethodIsStatic;
    private readonly Dictionary<string, FnDecl> _inlineMethods = new(StringComparer.Ordinal);
    private readonly Dictionary<string, FnDecl> _methods = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _qualifiedFunctions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, EnumDecl> _qualifiedEnums = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _qualifiedGlobals = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Expr> _qualifiedRawcodeConstants = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _qualifiedClasses = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _qualifiedInterfaces = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _qualifiedDelegates = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _delegateNamespaces = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DelegateDecl> _delegateDeclarations = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _interfaceNamespaces = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _classNamespaces = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string[]> _namespaceUsings = new(StringComparer.Ordinal);
    private readonly Dictionary<FnDecl, string> _methodNamespaces = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, List<FnDecl>> _operatorMethods = new(StringComparer.Ordinal);
    private readonly Dictionary<string, EnumDecl> _enums = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Dictionary<string, string>> _classFields = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<string>> _classBaseCandidates = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _classBaseIdentities = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _classBaseStableSymbols = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Dictionary<string, FnDecl>> _interfaceMethods = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<string>> _interfaceBases = new(StringComparer.Ordinal);

    public Codegen(bool headless = false)
    {
        _headless = headless;
    }

    public string Emit(NsUnit unit, IEnumerable<NsUnit>? imports = null, bool finalizeHooks = true)
    {
        _unit = unit;
        _namespaceName = unit.Name;
        _boundLambdas = unit.BoundLambdas;
        _subscriptions = unit.Subscriptions;

        if (imports is not null)
        {
            foreach (var imported in imports)
            {
                _namespaceUsings[imported.Name] = imported.Usings.ToArray();
                foreach (var declaration in imported.Delegates ?? [])
                {
                    string identity = GetTypeIdentity(imported.Name, declaration.Name);
                    _qualifiedDelegates[NormalizeQualifiedTypeName(identity)] = identity;
                    _delegateNamespaces[identity] = imported.Name;
                    _delegateDeclarations[identity] = declaration;
                }
                foreach (var contract in imported.Interfaces ?? [])
                {
                    string identity = GetTypeIdentity(imported.Name, contract.Name);
                    _qualifiedInterfaces[NormalizeQualifiedTypeName(identity)] = identity;
                    _interfaceNamespaces[identity] = imported.Name;
                    _interfaceMethods[identity] = contract.Methods.ToDictionary(method => method.Name, StringComparer.Ordinal);
                    _interfaceBases[identity] = contract.BaseInterfaces;
                    _interfaceProperties[identity] = contract.Properties;
                    foreach (var method in contract.Methods) _methodNamespaces[method] = imported.Name;
                }

                foreach (var cls in imported.Classes)
                {
                    string identity = GetTypeIdentity(imported.Name, cls.Name);
                    _qualifiedClasses[NormalizeQualifiedTypeName(identity)] = identity;
                    _classNamespaces[identity] = imported.Name;
                    if (cls.IsReadOnlyStruct) _structs[identity] = cls;
                    _generics.Register(identity, cls);
                    _classFields[identity] = cls.Fields.ToDictionary(field => field.Name, field => field.Type, StringComparer.Ordinal);
                    _classBaseCandidates[identity] = cls.BaseTypes ?? [];
                    if (cls.Fields.Any(f => f.Property?.Getter is not null)) _customProperties.Add(identity);
                    foreach (var method in cls.Methods)
                    {
                        if (method.Operator is { } op)
                            RegisterOperator(identity, op, method);
                        else
                            _methods[identity + "." + method.Name] = method;
                        _methodNamespaces[method] = imported.Name;
                    }
                }
                foreach (var en in imported.Enums)
                {
                    _enums[en.Name] = en;
                    _qualifiedEnums[imported.Name + "." + en.Name] = en;
                }
                foreach (var field in imported.Fields)
                    _qualifiedGlobals[imported.Name + "." + field.Name] = field.Name;
                foreach (var constant in imported.Consts)
                {
                    string key = NormalizeQualifiedTypeName(imported.Name + "." + constant.Name);
                    _qualifiedGlobals[key] = constant.Name;
                    if (constant.Value is RawExpr)
                        _qualifiedRawcodeConstants[key] = constant.Value;
                }
                foreach (var fn in imported.Functions.Where(function => !function.IsHook))
                {
                    _methods[fn.Name] = fn;
                    _methodNamespaces[fn] = imported.Name;
                    _qualifiedFunctions[imported.Name + "." + fn.Name] = fn.Name;
                }
            }
        }

        _namespaceUsings[unit.Name] = unit.Usings.ToArray();
        foreach (var declaration in unit.Delegates ?? [])
        {
            string identity = GetTypeIdentity(unit.Name, declaration.Name);
            _qualifiedDelegates[NormalizeQualifiedTypeName(identity)] = identity;
            _delegateNamespaces[identity] = unit.Name;
            _delegateDeclarations[identity] = declaration;
        }
        foreach (var contract in unit.Interfaces ?? [])
        {
            string identity = GetTypeIdentity(unit.Name, contract.Name);
            _qualifiedInterfaces[NormalizeQualifiedTypeName(identity)] = identity;
            _interfaceNamespaces[identity] = unit.Name;
            _interfaceMethods[identity] = contract.Methods.ToDictionary(method => method.Name, StringComparer.Ordinal);
            _interfaceBases[identity] = contract.BaseInterfaces;
            _interfaceProperties[identity] = contract.Properties;
            foreach (var method in contract.Methods) _methodNamespaces[method] = unit.Name;
        }

        foreach (var cls in unit.Classes)
        {
            string identity = GetTypeIdentity(unit.Name, cls.Name);
            _qualifiedClasses[NormalizeQualifiedTypeName(identity)] = identity;
            _classNamespaces[identity] = unit.Name;
            if (cls.IsReadOnlyStruct) _structs[identity] = cls;
            _generics.Register(identity, cls);
            _classFields[identity] = cls.Fields.ToDictionary(field => field.Name, field => field.Type, StringComparer.Ordinal);
            _classBaseCandidates[identity] = cls.BaseTypes ?? [];
            if (cls.Fields.Any(f => f.Property?.Getter is not null)) _customProperties.Add(identity);
            foreach (var m in cls.Methods)
            {
                if (m.Operator is { } op)
                    RegisterOperator(identity, op, m);
                else
                    _methods[identity + "." + m.Name] = m;
                _methodNamespaces[m] = unit.Name;
            }
        }
        foreach (var candidate in _classBaseCandidates)
        {
            var baseClass = candidate.Value
                .Select(typeName =>
                {
                    string ownerNamespace = _classNamespaces.GetValueOrDefault(candidate.Key, _namespaceName ?? string.Empty);
                    string identity = ResolveQualifiedClassIdentity(typeName, ownerNamespace);
                    return (Identity: identity, LuaName: ResolveQualifiedClassLuaName(identity),
                        StableLuaName: GetQualifiedClassSymbol(_classNamespaces.GetValueOrDefault(identity, ownerNamespace), GetShortTypeName(identity)));
                })
                .FirstOrDefault(candidateType => _classFields.ContainsKey(candidateType.Identity));
            if (baseClass.Identity is not null)
            {
                _classBaseIdentities[candidate.Key] = baseClass.Identity;
                _classBaseStableSymbols[candidate.Key] = baseClass.StableLuaName;
            }
        }

        foreach (var en in unit.Enums)
        {
            _enums[en.Name] = en;
            _qualifiedEnums[unit.Name + "." + en.Name] = en;
        }
        foreach (var field in unit.Fields)
            _qualifiedGlobals[unit.Name + "." + field.Name] = field.Name;
        foreach (var constant in unit.Consts)
        {
            string key = NormalizeQualifiedTypeName(unit.Name + "." + constant.Name);
            _qualifiedGlobals[key] = constant.Name;
            if (constant.Value is RawExpr)
                _qualifiedRawcodeConstants[key] = constant.Value;
        }
        foreach (var fn in unit.Functions.Where(function => !function.IsHook))
        {
            _methods[fn.Name] = fn;
            _methodNamespaces[fn] = unit.Name;
            _qualifiedFunctions[unit.Name + "." + fn.Name] = fn.Name;
        }

        // collect inline
        foreach (var kv in _methods)
            if (kv.Value.Attributes?.Contains("Inline") == true)
                _inlineMethods[kv.Key] = kv.Value;

        var hasInit = unit.Functions.Any(f => f.Name == "OnInit");
        if (unit.Functions.Any(function => function.IsHook))
            EmitHookRuntime();
        Line($"-- {unit.Name}  (JASS# → Lua)");
        if (unit.Usings.Count > 0)
            Line("-- usings: " + string.Join(", ", unit.Usings));
        if (!_headless)
            Line("if not BJDebugMsg then function BJDebugMsg(s) print(s) end end");
        Line("");
        foreach (var f in unit.Fields)
            Line(f.IsArray ? $"{f.Name} = {{}}" : $"{f.Name} = nil");
        if (unit.Fields.Count > 0) Line("");
        foreach (var c in unit.Consts.Where(c => !c.IsConstexpr))
            Line($"local {c.Name} = {EmitExpr(c.Value)}");
        foreach (var en in unit.Enums) EmitEnum(en);
        if (unit.Consts.Count > 0) Line("");
        foreach (var cls in GetClassEmissionOrder(unit.Classes)) EmitClassLua(cls);
        foreach (var fn in unit.Functions.Where(function => !function.IsHook)) EmitFnLua(fn);
        EmitHooksLua(unit.Functions.Where(function => function.IsHook));
        if (!_headless)
            EmitLuaEntry(hasInit);

        Runtime.PrependTo(_lines);
        if (_needsDelegateCache) _lines.Insert(0, EventRuntime.DelegateCache);
        if (_needsObservable) _lines.Insert(0, EventRuntime.Observable);
        if (_needsObservable || unit.Classes.Any(cls => cls.Fields.Any(field => field.IsEvent)))
            _lines.Insert(0, EventRuntime.Events);
        if (finalizeHooks)
            Line("if __jasssharp_apply_hooks then __jasssharp_apply_hooks() end");
        return string.Join("\n", _lines) + "\n";
    }

    private void EmitHookRuntime()
    {
        Line("if not __jasssharp_hook_registry then");
        _indent++;
        Line("__jasssharp_hook_registry = {}");
        Line("function __jasssharp_register_hook(name, factory)");
        _indent++;
        Line("if __jasssharp_hooks_applied then error(\"JASS# hook registered after finalization: \" .. name) end");
        Line("local chain = __jasssharp_hook_registry[name]");
        Line("if not chain then chain = {}; __jasssharp_hook_registry[name] = chain end");
        Line("chain[#chain + 1] = factory");
        _indent--;
        Line("end");
        Line("function __jasssharp_apply_hooks()");
        _indent++;
        Line("if __jasssharp_hooks_applied then return end");
        Line("local replacements = {}");
        Line("for name, chain in pairs(__jasssharp_hook_registry) do");
        _indent++;
        Line("local current = _G[name]");
        Line("if type(current) ~= \"function\" then error(\"JASS# hook target is not a function: \" .. name) end");
        Line("for i = #chain, 1, -1 do current = chain[i](current) end");
        Line("replacements[name] = current");
        _indent--;
        Line("end");
        Line("for name, replacement in pairs(replacements) do _G[name] = replacement end");
        Line("__jasssharp_hooks_applied = true");
        _indent--;
        Line("end");
        _indent--;
        Line("end");
        Line("");
    }

    private void EmitLuaEntry(bool hasInit)
    {
        Line("function config()");
        Line("end");
        Line("");

        Line("function main()");
        Line("    InitBlizzard()");

        if (hasInit)
        {
            string initializerName = $"{_namespaceName}_OnInit";

            Line($"    local ok, err = pcall({initializerName})");
            Line("    if not ok then");
            Line("        print(\"JASS# OnInit error: \" .. tostring(err))");
            Line("        BJDebugMsg(\"JASS# OnInit error: \" .. tostring(err))");
            Line("    end");
        }

        Line("end");
    }

    private IEnumerable<ClassDecl> GetClassEmissionOrder(IEnumerable<ClassDecl> classes)
    {
        var byName = classes.ToDictionary(cls => GetTypeIdentity(_namespaceName ?? string.Empty, cls.Name), StringComparer.Ordinal);
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var ordered = new List<ClassDecl>();

        void Visit(ClassDecl cls)
        {
            string identity = GetTypeIdentity(_namespaceName ?? string.Empty, cls.Name);
            if (!visited.Add(identity))
                return;
            if (_classBaseIdentities.TryGetValue(identity, out var baseIdentity) &&
                byName.TryGetValue(baseIdentity, out var baseClass))
                Visit(baseClass);
            ordered.Add(cls);
        }

        foreach (var cls in classes)
            Visit(cls);
        return ordered;
    }

    private void EmitClassLua(ClassDecl cls)
    {
        _className = cls.Name;
        _classIdentity = GetTypeIdentity(_namespaceName ?? string.Empty, cls.Name);
        _classLuaSymbol = GetQualifiedClassSymbol(_namespaceName ?? string.Empty, cls.Name);
        Line($"{cls.Name} = {{}}");
        Line($"{GetQualifiedClassSymbol(_namespaceName ?? string.Empty, cls.Name)} = {cls.Name}");
        Line($"{cls.Name}.__index = {cls.Name}");
        if (_classBaseStableSymbols.TryGetValue(_classIdentity, out var baseClassName))
            Line($"setmetatable({cls.Name}, {{ __index = {baseClassName} }})");

        _currentMethodIsStatic = false;
        EmitProperties(cls);
        EmitConstructor(cls, cls.Ctor, 0);
        for (int i = 0; i < cls.AdditionalConstructors.Count; i++)
            EmitConstructor(cls, cls.AdditionalConstructors[i], i + 1);

        foreach (var m in cls.Methods)
        {
            string luaName = _unit.MethodNames.GetValueOrDefault(m, m.Name);
            _currentMethodIsStatic = m.IsStatic;
            _locals = m.Params.ToDictionary(p => p.Name, p => ResolveQualifiedTypeIdentity(p.Type, _namespaceName), StringComparer.Ordinal);
            if (m.Operator is { } op)
            {
                Line($"function {cls.Name}.{OperatorFunctionName(m)}({string.Join(", ", m.Params.Select(p => p.Name))})");
            }
            else if (m.IsStatic)
            {
                Line($"function {cls.Name}.{luaName}({string.Join(", ", m.Params.Select(p => p.Name))})");
            }
            else
            {
                Line($"function {cls.Name}:{luaName}({string.Join(", ", m.Params.Select(p => p.Name))})");
            }
            _indent++;
            EmitStmts(m.Body);
            _indent--;
            Line("end");
        }
        EmitOperatorMetamethods(cls);
        if (cls.IsReadOnlyStruct) EmitValueEquality(cls);
        Line("");
        _currentMethodIsStatic = false;
        _className = null;
        _classIdentity = null;
        _classLuaSymbol = null;
    }

    private void RegisterOperator(string owner, string op, FnDecl method)
    {
        string key = owner + "|" + op;
        if (!_operatorMethods.TryGetValue(key, out var overloads))
            _operatorMethods[key] = overloads = [];
        overloads.Add(method);
    }

    private static string OperatorFunctionName(FnDecl method)
    {
        string opName = method.Operator switch
        {
            "+" => "Add", "-" => "Subtract", "*" => "Multiply", "/" => "Divide", "%" => "Modulo",
            "==" => "Equal", "!=" => "NotEqual", "<" => "LessThan", ">" => "GreaterThan",
            "<=" => "LessThanOrEqual", ">=" => "GreaterThanOrEqual",
            _ => throw new InvalidOperationException($"unknown operator {method.Operator}")
        };
        string signature = string.Join("_", method.Params.Select(p =>
            new string(p.Type.Select(ch => char.IsLetterOrDigit(ch) || ch == '_' ? ch : '_').ToArray())));
        return "__operator_" + opName + (signature.Length == 0 ? "" : "_" + signature);
    }

    private void EmitOperatorMetamethods(ClassDecl cls)
    {
        var groups = cls.Methods
            .Where(method => method.Operator is not null && LuaMetamethod(method.Operator, method.Params.Count) is not null)
            .GroupBy(method => (Name: LuaMetamethod(method.Operator!, method.Params.Count)!, Arity: method.Params.Count));

        foreach (var group in groups)
        {
            string[] args = Enumerable.Range(0, group.Key.Arity).Select(index => "arg" + index).ToArray();
            Line($"function {cls.Name}.{group.Key.Name}({string.Join(", ", args)})");
            _indent++;
            foreach (var method in group)
            {
                string condition = string.Join(" and ", method.Params.Select((parameter, index) =>
                    LuaTypeCheck(parameter.Type, args[index], _methodNamespaces.GetValueOrDefault(method))));
                Line($"if {condition} then return {_classLuaSymbol ?? cls.Name}.{OperatorFunctionName(method)}({string.Join(", ", args)}) end");
            }
            Line("return nil");
            _indent--;
            Line("end");
        }
    }

    private string LuaTypeCheck(string type, string expression, string? declaringNamespace = null) => type switch
    {
        "int" or "float" => $"type({expression}) == \"number\"",
        "bool" => $"type({expression}) == \"boolean\"",
        "string" => $"type({expression}) == \"string\"",
        _ => $"getmetatable({expression}) == {ResolveQualifiedClassLuaName(type, declaringNamespace)}"
    };

    private static string? LuaMetamethod(string op, int arity) => (op, arity) switch
    {
        ("+", 2) => "__add",
        ("-", 2) => "__sub",
        ("-", 1) => "__unm",
        ("*", 2) => "__mul",
        ("/", 2) => "__div",
        ("%", 2) => "__mod",
        ("==", 2) => "__eq",
        ("<", 2) => "__lt",
        ("<=", 2) => "__le",
        _ => null
    };

    private void EmitEnum(EnumDecl en)
    {
        int next = 0;
        foreach (var m in en.Members)
        {
            string value;
            var initializer = m.Value is { } expr ? _unit.Folded.GetValueOrDefault(expr, expr) : null;
            if (initializer is NumExpr n && TryParseInt32Literal(n.Text, out var v))
            {
                value = EmitNumber(n.Text);
                next = unchecked(v + 1);
            }
            else if (m.Value is not null)
            {
                value = EmitExpr(m.Value);
                next++;
            }
            else
            {
                value = next.ToString();
                next++;
            }

            Line($"{en.Name}_{m.Name} = {value}");
        }

        // ToString helper
        Line($"function {en.Name}_ToString(v)");
        _indent++;
        foreach (var m in en.Members)
            Line($"if v == {en.Name}_{m.Name} then return \"{m.Name}\" end");
        Line("return \"?\"");
        _indent--;
        Line("end");
        Line("");
    }

    private string? _namespaceName;

    private void EmitHooksLua(IEnumerable<FnDecl> hooks)
    {
        foreach (var hook in hooks)
        {
            string parameters = string.Join(", ", hook.Params.Select(parameter => parameter.Name));
            Line($"__jasssharp_register_hook(\"{hook.Name}\", function(__jasssharp_original)");
            _indent++;
            Line($"return function({parameters})");
            _indent++;
            Line("local original = __jasssharp_original");

            _className = null;
            _currentMethodIsStatic = false;
            _locals = hook.Params.ToDictionary(
                parameter => parameter.Name,
                parameter => ResolveQualifiedTypeIdentity(parameter.Type, _namespaceName),
                StringComparer.Ordinal);
            _locals["original"] = "function";

            EmitStmts(hook.Body, hook.Attributes?.Contains("Trace") == true);
            _indent--;
            Line("end");
            _indent--;
            Line("end)");
            Line("");
        }
    }

    private void EmitFnLua(FnDecl fn)
    {
        _locals = fn.Params.ToDictionary(
            p => p.Name,
            p => ResolveQualifiedTypeIdentity(p.Type, _namespaceName),
            StringComparer.Ordinal);

        string functionName = fn.Name == "OnInit"
            ? $"{_namespaceName}_OnInit"
            : fn.Name;

        Line($"function {functionName}({string.Join(", ", fn.Params.Select(p => p.Name))})");

        _indent++;
        EmitStmts(fn.Body, fn.Attributes?.Contains("Trace") == true);
        _indent--;

        Line("end");
        Line("");
    }

    private void EmitStmts(List<Stmt> ss, bool trace = false)
    {
        for (int statementIndex = 0; statementIndex < ss.Count; statementIndex++)
        {
            var s = ss[statementIndex];
            if (!trace && _structs.Count != 0 && s is VarStmt { Init: NewExpr creation } local &&
                TryEmitStructLocal(ss, statementIndex, local, creation))
                continue;
            if (trace)
            {
                var loc = s switch
                {
                    VarStmt v => $"{v.Line}:{v.Col}",
                    AssignStmt a => $"{a.Target.Line}:{a.Target.Col}",
                    ExprStmt e => $"{e.Expr.Line}:{e.Expr.Col}",
                    ReturnStmt r => r.Expr is null ? "return" : $"{r.Expr.Line}:{r.Expr.Col}",
                    IfStmt i => $"{i.Cond.Line}:{i.Cond.Col}",
                    WhileStmt w => $"{w.Cond.Line}:{w.Cond.Col}",
                    ForStmt f => f.Init is VarStmt vs ? $"{vs.Line}:{vs.Col}" : "for",
                    ForeachStmt foreachLoop => $"{foreachLoop.Line}:{foreachLoop.Col}",
                    DoWhileStmt loop => $"{loop.Line}:{loop.Col}",
                    RawLuaStmt raw => $"{raw.Line}:{raw.Col}",
                    _ => "?"
                };
                var msg = $"[trace] {loc}";
                Line(_headless ? $"print(\"{Esc(msg)}\")" : $"BJDebugMsg(\"{Esc(msg)}\")");
            }
            switch (s)
            {
                case VarStmt v:
                    var inferredType = v.Type == "var" && v.Init is not null
                        ? InferType(v.Init) ?? throw new InvalidOperationException($"Не удалось вывести тип переменной {v.Name}")
                        : v.Type;
                    if (v.Init is NewExpr initialized && NeedsWrites(initialized) && !v.IsConstexpr)
                    {
                        EmitInitializedLocal(initialized, v.Name);
                        _locals[v.Name] = ResolveQualifiedTypeIdentity(inferredType, _namespaceName);
                        break;
                    }
                    _locals[v.Name] = ResolveQualifiedTypeIdentity(inferredType, _namespaceName);
                    if (v.IsConstexpr) break;
                    var init = v.Init is null ? null : EmitExpr(v.Init);
                    if (init is not null)
                        Line($"local {v.Name} = {init}");
                    else if (inferredType.EndsWith("[]", StringComparison.Ordinal))
                        Line($"local {v.Name} = {{}}");
                    else
                        Line($"local {v.Name}");
                    break;
                case AssignStmt a when _subscriptions.Contains(a) && a.Value is BinaryExpr operation:
                    var subscribe = operation.Op == "+" ? "add" : "remove";
                    Line($"{EmitExpr(a.Target)}:{subscribe}({EmitExpr(operation.Right)})");
                    break;
                case AssignStmt { Target: MemberExpr member, Value: BinaryExpr binary }
                    when ReferenceEquals(member, binary.Left) && member.Object is not (NameExpr or ThisExpr) &&
                         RecvType(member.Object) is { } receiverType &&
                         (TryGetClassField(receiverType, member.Name, out _) || InterfacePropertyType(receiverType, member.Name) is not null):
                    EmitCompoundMember(member, binary, receiverType);
                    break;
                case AssignStmt a:
                    EmitAssign(a.Target, a.Value);
                    break;
                case ExprStmt e:
                    if (TryEmitInline(e.Expr))
                        break;
                    if (!EmitChain(e.Expr))
                    {
                        // Lua accepts a call statement, but not a bare arithmetic expression.
                        var ex = e.Expr is CallExpr call ? EmitCall(call) : EmitExpr(e.Expr);
                        // A leading '(' could continue a call on the preceding Lua line.
                        Line(ex.StartsWith('(') ? ";" + ex : ex);
                    }
                    break;
                case ReturnStmt { Expr: NewExpr returned } when NeedsWrites(returned):
                    EmitInitializedLocal(returned, null);
                    break;
                case ReturnStmt r:
                    Line(r.Expr is null ? "return" : $"return {EmitExpr(r.Expr)}");
                    break;
                case BreakStmt:
                    if (_loopTargets.Count == 0)
                        throw new InvalidOperationException("break outside loop reached Lua code generation");
                    var breakTarget = _loopTargets.Peek();
                    if (breakTarget.BreakFlag is null)
                        Line("break");
                    else
                    {
                        Line($"{breakTarget.BreakFlag} = true");
                        Line($"goto {breakTarget.ContinueLabel}");
                    }
                    break;
                case ContinueStmt:
                    if (_loopTargets.Count == 0)
                        throw new InvalidOperationException("continue outside loop reached Lua code generation");
                    Line($"goto {_loopTargets.Peek().ContinueLabel}");
                    break;
                case IfStmt i:
                    Line($"if {EmitExpr(i.Cond)} then");
                    _indent++;
                    EmitStmts(i.Then, trace);
                    _indent--;
                    if (i.Else is not null)
                    {
                        Line("else");
                        _indent++;
                        EmitStmts(i.Else, trace);
                        _indent--;
                    }
                    Line("end");
                    break;
                case WhileStmt w:
                {
                    string label = $"__continue{++_loopCounter}";
                    Line($"while {EmitExpr(w.Cond)} do");
                    _indent++;
                    Line("do");
                    _indent++;
                    _loopTargets.Push((label, null));
                    EmitStmts(w.Body, trace);
                    _loopTargets.Pop();
                    _indent--;
                    Line("end");
                    Line($"::{label}::");
                    _indent--;
                    Line("end");
                    break;
                }
                case DoWhileStmt loop:
                {
                    string label = $"__continue{++_loopCounter}";
                    Line("repeat");
                    _indent++;
                    Line("do");
                    _indent++;
                    _loopTargets.Push((label, null));
                    EmitStmts(loop.Body, trace);
                    _loopTargets.Pop();
                    _indent--;
                    Line("end");
                    Line($"::{label}::");
                    _indent--;
                    Line($"until not ({EmitExpr(loop.Cond)})");
                    break;
                }
                case RawLuaStmt raw:
                    foreach (var rawLine in raw.Code.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
                        Line(rawLine);
                    break;
                case ForeachStmt foreachLoop:
                    EmitForeach(foreachLoop, trace);
                    break;
                case ForStmt f:
                {
                    if (f.Init is not null) EmitStmts([f.Init], trace);
                    string label = $"__continue{++_loopCounter}";
                    Line($"while {EmitExpr(f.Cond ?? new BoolExpr(true))} do");
                    _indent++;
                    Line("do");
                    _indent++;
                    _loopTargets.Push((label, null));
                    EmitStmts(f.Body, trace);
                    _loopTargets.Pop();
                    _indent--;
                    Line("end");
                    Line($"::{label}::");
                    if (f.Step is not null) EmitStmts([f.Step], trace);
                    _indent--;
                    Line("end");
                    break;
                }
            }
        }
    }

    private void EmitForeach(ForeachStmt loop, bool trace)
    {
        string collectionType = InferType(loop.Collection) ?? throw new InvalidOperationException(
            $"Не удалось определить тип коллекции foreach в строке {loop.Line}");
        string collection = EmitExpr(loop.Collection);
        var savedLocals = _locals;
        _locals = new Dictionary<string, string>(savedLocals, StringComparer.Ordinal);
        int id = ++_foreachCounter;
        string label = $"__continue_foreach{id}";

        if (collectionType == "group")
        {
            string breakFlag = $"__foreachBreak{id}";
            Line($"local {breakFlag} = false");
            Line($"ForGroup({collection}, function()");
            _indent++;
            Line($"if not {breakFlag} then");
            _indent++;
            Line($"local {loop.Name} = GetEnumUnit()");
            Line("do");
            _indent++;
            _locals[loop.Name] = "unit";
            _loopTargets.Push((label, breakFlag));
            EmitStmts(loop.Body, trace);
            _loopTargets.Pop();
            _indent--;
            Line("end");
            _indent--;
            Line("end");
            Line($"::{label}::");
            _indent--;
            Line("end)");
            _locals = savedLocals;
            return;
        }

        string collectionName = $"__foreachCollection{id}";
        string indexName = $"__foreachIndex{id}";
        string valueName = $"__foreachValue{id}";
        Line($"local {collectionName} = {collection}");

        if (collectionType.EndsWith("[]", StringComparison.Ordinal))
        {
            string elementType = collectionType[..^2];
            Line($"for {indexName} = 1, #{collectionName} do");
            _indent++;
            _locals[loop.Name] = elementType;
            Line($"local {loop.Name} = {Runtime.Require("__collection_load")}({collectionName}[{indexName}])");
        }
        else if (TryGetGenericArguments(collectionType, out var genericName, out var genericArgs) &&
                 genericName == "ObservableCollection")
        {
            Line($"for {indexName} = 0, {collectionName}.Count - 1 do");
            _indent++;
            _locals[loop.Name] = genericArgs[0];
            Line($"local {loop.Name} = {collectionName}:get({indexName})");
        }
        else if (TryGetGenericArguments(collectionType, out genericName, out genericArgs) &&
                 (genericName is "List" or "Queue" or "Stack"))
        {
            string elementType = genericArgs[0];
            if (genericName == "Queue")
                Line($"for {indexName} = {collectionName}._first, {collectionName}._last do");
            else if (genericName == "Stack")
                Line($"for {indexName} = #{collectionName}._items, 1, -1 do");
            else
                Line($"for {indexName} = 1, #{collectionName} do");
            _indent++;
            _locals[loop.Name] = elementType;
            Line(genericName == "Queue"
                ? $"local {loop.Name} = {Runtime.Require("__collection_load")}({collectionName}._items[{indexName}])"
                : genericName == "Stack"
                    ? $"local {loop.Name} = {Runtime.Require("__collection_load")}({collectionName}._items[{indexName}])"
                    : $"local {loop.Name} = {Runtime.Require("__collection_load")}({collectionName}[{indexName}])");
        }
        else if (TryGetGenericArguments(collectionType, out genericName, out genericArgs) &&
                 genericName == "Dictionary")
        {
            string pairType = $"KeyValuePair<{genericArgs[0]},{genericArgs[1]}>";
            Line($"for {indexName}, {valueName} in pairs({collectionName}._items) do");
            _indent++;
            _locals[loop.Name] = pairType;
            Line($"local {loop.Name} = {{ Key = {indexName}, Value = {Runtime.Require("__collection_load")}({valueName}) }}");
        }
        else
            throw new NotSupportedException(
                $"foreach does not support collection type '{collectionType}' (line {loop.Line})");

        Line("do");
        _indent++;
        _loopTargets.Push((label, null));
        EmitStmts(loop.Body, trace);
        _loopTargets.Pop();
        _indent--;
        Line("end");
        Line($"::{label}::");
        _indent--;
        Line("end");
        _locals = savedLocals;
    }

    private bool TryEmitInline(Expr e)
    {
        if (e is not CallExpr c || _unit.Targets.ContainsKey(c)) return false;

        FnDecl? meth = null;
        string? recvName = null;
        List<Expr> args = c.Args;

        if (c.Callee is NameExpr id && _inlineMethods.TryGetValue(id.Name, out meth))
        {
            // free function
        }
        else if (c.Callee is MemberExpr mem)
        {
            var key = (RecvType(mem.Object) ?? "") + "." + mem.Name;
            if (!_inlineMethods.TryGetValue(key, out meth)) return false;
            recvName = EmitExpr(mem.Object);
        }
        else return false;

        // Never splice a callee's return into the containing function.
        if (meth is null || meth.ReturnType != "void" || meth.Attributes?.Contains("Trace") == true ||
            meth.Body.Any(s => s is not (VarStmt or AssignStmt or ExprStmt)))
            return false;

        // save locals
        var saved = new Dictionary<string, string>(_locals, StringComparer.Ordinal);

        // bind params
        for (int i = 0; i < meth.Params.Count && i < args.Count; i++)
        {
            var p = meth.Params[i];
            var argExpr = EmitExpr(args[i]);
            // simple: introduce temp or just substitute by emitting as local
            Line($"local {p.Name} = {argExpr}");
            _locals[p.Name] = ResolveQualifiedTypeIdentity(p.Type, _methodNamespaces.GetValueOrDefault(meth) ?? _namespaceName);
        }

        // if method, bind self/this
        if (recvName is not null && _className is not null)
        {
            Line($"local self = {recvName}");
        }

        EmitStmts(meth.Body);

        // restore locals
        _locals = saved;
        return true;
    }

    private void EmitAssign(Expr target, Expr value)
    {
        if (target is IndexExpr index && RecvType(index.Object) is { } owner && IsGenericType(owner, "ObservableCollection"))
        {
            Line($"{EmitExpr(index.Object)}:set({ObservableIndex(index.Index)}, {EmitExpr(value)})");
            return;
        }
        if (target is IndexExpr dictionaryIndex &&
            RecvType(dictionaryIndex.Object) is { } dictionaryType &&
            IsGenericType(dictionaryType, "Dictionary"))
        {
            Line($"{Runtime.Require("__dictionary_set")}({EmitExpr(dictionaryIndex.Object)}, {EmitExpr(dictionaryIndex.Index)}, {EmitExpr(value)})");
            return;
        }

        if (target is MemberExpr m)
        {
            var rt = RecvType(m.Object);
            var prop = rt is null ? null : NativeTable.Find(rt, m.Name);
            if (prop?.Kind == MemberKind.GetSet && prop.Write is not null)
            {
                var call = Apply(prop.Write, EmitExpr(m.Object), [EmitExpr(value)]);
                Line(call);
                return;
            }
        }
        var left = EmitExpr(target);
        var v = EmitExpr(value);
        Line($"{left} = {v}");
    }

    private bool EmitChain(Expr e)
    {
        var parts = new List<(Expr Recv, string Name, List<Expr> Args)>();
        var cur = e;
        while (cur is CallExpr { Callee: MemberExpr mem } call)
        {
            if (_unit.Targets.TryGetValue(call, out var binding) && binding.ExtensionCall) return false;
            parts.Insert(0, (mem.Object, mem.Name, call.Args));
            cur = mem.Object;
        }
        if (parts.Count == 0) return false;
        var rt = RecvType(parts[0].Recv);
        if (rt is null || NativeTable.Find(rt, parts[0].Name) is null) return false;
        var recv = EmitExpr(parts[0].Recv);
        foreach (var p in parts)
        {
            var prop = NativeTable.Find(rt, p.Name);
            if (prop?.Kind != MemberKind.Method) return false;
            var args = p.Args.Select(EmitExpr).ToList();
            var call = Apply(prop.Read, recv, args);
            Line(call);
        }
        return true;
    }

    private bool IsStringish(Expr e) =>
        InferType(e) == "string" ||
        (e is BinaryExpr b && b.Op == "+" && (IsStringish(b.Left) || IsStringish(b.Right)));

    private string Concat(Expr left, Expr right)
    {
        var l = ToStringExpr(left);
        var r = ToStringExpr(right);
        return $"({l} .. {r})";
    }

    private string EmitInterpolated(InterpolatedExpr expression)
    {
        var parts = new List<string>();
        foreach (var part in expression.Parts)
        {
            if (part.Text is not null)
                parts.Add($"\"{Esc(part.Text)}\"");
            else if (part.Expression is not null)
                parts.Add(ToStringExpr(part.Expression));
        }

        return parts.Count switch
        {
            0 => "\"\"",
            1 => parts[0],
            _ => $"({string.Join(" .. ", parts)})"
        };
    }

    private string ToStringExpr(Expr e)
    {
        if (e is NullExpr)
            return "\"\"";

        var t = InferType(e);
        var emitted = EmitExpr(e);
        return t switch
        {
            "int" => $"tostring({emitted})",
            "float" => $"tostring({emitted})",
            "bool" => $"tostring({emitted})",
            "string" => $"({emitted} or \"\")",
            "unit" => $"GetUnitName({emitted})",
            "player" => $"GetPlayerName({emitted})",
            "item" => $"GetItemName({emitted})",
            _ => $"tostring({emitted})"
        };
    }

    private string? InferType(Expr e) => e switch
    {
        _ when _unit.Folded.TryGetValue(e, out var value) => InferType(value),
        NameExpr n when _locals.TryGetValue(n.Name, out var t) => t,
        NameExpr n when CurrentFieldType(n.Name) is { } fieldType => fieldType,
        ThisExpr => _classIdentity,
        NewExpr n => ResolveQualifiedTypeIdentity(_unit.CreationType(n), _namespaceName),
        NumExpr n => IsFloatingLiteral(n.Text) ? "float" : "int",
        StrExpr => "string",
        InterpolatedExpr => "string",
        BoolExpr => "bool",
        UnaryExpr u when u.Op == "!" => "bool",
        UnaryExpr u => InferType(u.Inner),
        BinaryExpr b => InferBinaryType(b),
        MemberExpr m => InferMemberType(m),
        CallExpr c => InferCallType(c),
        IndexExpr ix => InferIndexType(ix),
        _ => null
    };

    private string? CurrentFieldType(string name)
    {
        if (_currentMethodIsStatic || _className is null || _locals.ContainsKey(name))
            return null;

        return TryGetClassField(_classIdentity ?? _className, name, out var type) ? type : null;
    }

    private FnDecl? FindInterfaceMethod(string interfaceName, string methodName)
    {
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Stack<string>();
        pending.Push(interfaceName);
        while (pending.Count > 0)
        {
            string current = pending.Pop();
            if (!visited.Add(current))
                continue;
            if (_interfaceMethods.TryGetValue(current, out var methods) &&
                methods.TryGetValue(methodName, out var method))
                return method;
            if (_interfaceBases.TryGetValue(current, out var parents))
                foreach (string parent in parents)
                    pending.Push(ResolveQualifiedInterfaceIdentity(parent, _interfaceNamespaces.GetValueOrDefault(current)));
        }
        return null;
    }

    private FnDecl? FindClassMethod(string className, string methodName)
    {
        string? current = className;
        var visited = new HashSet<string>(StringComparer.Ordinal);
        while (current is not null && visited.Add(current))
        {
            if (_generics.Lookup(current)?.Methods.FirstOrDefault(m => m.Name == methodName) is { } bound)
            {
                _methodNamespaces[bound] = _classNamespaces[Definition(current)];
                return bound;
            }
            if (_methods.TryGetValue(current + "." + methodName, out var method))
                return method;
            current = _classBaseIdentities.GetValueOrDefault(Definition(current));
        }
        return null;
    }

    private string EmitBoundMethodGroup(Expr receiverExpression, FnDecl method)
    {
        string receiverName = "__delegateReceiver";
        string[] parameters = Enumerable.Range(1, method.Params.Count)
            .Select(index => "__delegateArg" + index.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .ToArray();
        string arguments = string.Join(", ", parameters);
        string invocation = $"{receiverName}:{method.Name}({arguments})";
        string body = method.ReturnType == "void"
            ? invocation
            : "return " + invocation;

        // Capture the receiver once. This preserves bound-method semantics even when
        // the receiver expression has side effects or the callback outlives the scope.
        _needsDelegateCache = true;
        return $"__jasssharp_bind({EmitExpr(receiverExpression)}, \"{method.Name}\", function({receiverName}) return function({arguments}) {body} end end)";
    }

    private bool TryGetClassField(string className, string fieldName, out string type)
    {
        string? current = className;
        var visited = new HashSet<string>(StringComparer.Ordinal);
        while (current is not null && visited.Add(current))
        {
            if (_generics.Lookup(current)?.Fields.FirstOrDefault(f => f.Name == fieldName) is { } field)
            {
                type = ResolveQualifiedTypeIdentity(field.Type, _classNamespaces[Definition(current)]);
                return true;
            }
            if (_classFields.TryGetValue(current, out var fields) &&
                fields.TryGetValue(fieldName, out var fieldType))
            {
                type = ResolveQualifiedTypeIdentity(fieldType, _classNamespaces.GetValueOrDefault(current));
                return true;
            }
            current = _classBaseIdentities.GetValueOrDefault(Definition(current));
        }
        type = null!;
        return false;
    }

    private bool ShouldEmitCurrentField(string name) =>
        CurrentFieldType(name) is not null;

    private static bool IsFloatingLiteral(string text) =>
        !text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) &&
        (text.Contains('.') || text.Contains('e') || text.Contains('E'));

    private string? InferBinaryType(BinaryExpr expression)
    {
        var overload = FindOperator(InferType(expression.Left), InferType(expression.Right), expression.Op, [expression.Left, expression.Right]);
        if (overload is { } resolved)
            return ResolveQualifiedTypeIdentity(resolved.Method.ReturnType, _methodNamespaces.GetValueOrDefault(resolved.Method));

        if (expression.Op is "==" or "!=" or "<" or ">" or "<=" or ">=" or "&&" or "||")
            return "bool";

        if (expression.Op == "+" &&
            (InferType(expression.Left) == "string" || InferType(expression.Right) == "string"))
            return "string";

        var leftType = InferType(expression.Left);
        var rightType = InferType(expression.Right);

        if (leftType == "float" || rightType == "float")
            return "float";

        if (leftType == "int" && rightType == "int")
            return "int";

        return null;
    }

    private string? InferIndexType(IndexExpr expression)
    {
        string? indexedType = InferType(expression.Object);
        if (indexedType == "string")
            return "string";
        if (indexedType is not null && indexedType.EndsWith("[]", StringComparison.Ordinal))
            return indexedType[..^2];
        if (indexedType is not null && TryGetGenericArguments(indexedType, out var collectionName, out var arguments))
        {
            if (collectionName is "List" or "ObservableCollection") return arguments[0];
            if (collectionName == "Dictionary") return arguments[1];
        }
        return null;
    }

    private string? InferMemberType(MemberExpr expression)
    {
        var receiverType = RecvType(expression.Object);
        if (receiverType is null)
            return null;

        if (expression.Name == "HandleId" && Warcraft3TypeHierarchy.IsHandleType(receiverType))
            return "int";

        if (expression.Name == "Count" &&
            (IsGenericType(receiverType, "List") || IsGenericType(receiverType, "ObservableCollection") ||
             IsGenericType(receiverType, "Queue") ||
             IsGenericType(receiverType, "Stack") ||
             IsGenericType(receiverType, "Dictionary")))
            return "int";

        if (TryGetGenericArguments(receiverType, out var genericName, out var genericArgs) &&
            genericName == "KeyValuePair" && genericArgs.Count == 2)
            return expression.Name switch { "Key" => genericArgs[0], "Value" => genericArgs[1], _ => null };

        if (genericName == "CollectionChange")
            return expression.Name switch
            {
                "Kind" => "string",
                "Index" or "OldIndex" => "int",
                "OldItem" or "NewItem" => genericArgs[0],
                _ => null
            };
        if (TryGetClassField(receiverType, expression.Name, out var fieldType))
            return fieldType;

        if (InterfacePropertyType(receiverType, expression.Name) is { } propertyType)
            return propertyType;

        var member = NativeTable.Find(receiverType, expression.Name);
        return member is null ? null : GetNativeReturnType(member.Read);
    }

    private (string Owner, FnDecl Method)? FindOperator(string? leftType, string? rightType, string op, IReadOnlyList<Expr> arguments)
    {
        if (op is "==" or "!=" && arguments.Any(argument => argument is NullExpr))
            return null;

        (string Owner, FnDecl Method)? best = null;
        int bestScore = int.MaxValue;

        foreach (string owner in new[] { leftType, rightType }.Where(t => !string.IsNullOrWhiteSpace(t)).Cast<string>().Distinct(StringComparer.Ordinal))
        {
            if (!_operatorMethods.TryGetValue(owner + "|" + op, out var overloads))
                continue;

            foreach (var method in overloads)
            {
                if (!method.IsStatic || method.Params.Count != arguments.Count)
                    continue;

                int score = 0;
                bool compatible = true;
                for (int index = 0; index < arguments.Count; index++)
                {
                    string? actual = InferType(arguments[index]);
                    string expected = ResolveQualifiedTypeIdentity(method.Params[index].Type, _methodNamespaces.GetValueOrDefault(method));
                    if (actual is null || actual == expected)
                        continue;
                    if (actual == "int" && expected == "float")
                    {
                        score++;
                        continue;
                    }

                    compatible = false;
                    break;
                }

                if (compatible && score < bestScore)
                {
                    best = (owner, method);
                    bestScore = score;
                }
            }
        }

        return best;
    }

    private string? InferCallType(CallExpr expression)
    {
        if (_unit.Targets.TryGetValue(expression, out var bound)) return bound.Result;
        if (TryGetCallableSignature(InferType(expression.Callee), out _, out var callableReturnType))
            return callableReturnType;

        if (expression.Callee is NameExpr name)
        {
            if (_methods.TryGetValue(name.Name, out var function))
                return ResolveQualifiedTypeIdentity(function.ReturnType, _methodNamespaces.GetValueOrDefault(function));

            if (NativeSigs.Map.TryGetValue(name.Name, out var native))
                return native.ReturnType;

            return null;
        }

        if (expression.Callee is MemberExpr member)
        {
            if (TryGetQualifiedName(member.Object, out var staticOwnerName))
            {
                string staticOwnerIdentity = ResolveQualifiedClassIdentity(staticOwnerName);
                if (_classNamespaces.ContainsKey(staticOwnerIdentity) &&
                    FindClassMethod(staticOwnerIdentity, member.Name) is { IsStatic: true } staticMethod)
                    return ResolveQualifiedTypeIdentity(staticMethod.ReturnType, _methodNamespaces.GetValueOrDefault(staticMethod));
            }

            if (member.Object is NameExpr className &&
                FindClassMethod(ResolveQualifiedClassIdentity(className.Name), member.Name) is { IsStatic: true } unqualifiedStaticMethod)
                return ResolveQualifiedTypeIdentity(unqualifiedStaticMethod.ReturnType, _methodNamespaces.GetValueOrDefault(unqualifiedStaticMethod));

            var receiverType = RecvType(member.Object);
            if (receiverType is null)
                return null;

            if (TryGetGenericArguments(receiverType, out var collectionName, out var collectionArgs))
            {
                if (collectionName == "Queue" && member.Name == "Enqueue") return "void";
                if (collectionName == "Queue" && (member.Name is "Dequeue" or "Peek")) return collectionArgs[0];
                if (collectionName == "Stack" && member.Name == "Push") return "void";
                if (collectionName == "Stack" && (member.Name is "Pop" or "Peek")) return collectionArgs[0];
                if (collectionName == "ObservableCollection" && member.Name is "Insert" or "RemoveAt" or "Move") return "void";
                if (collectionName is "List" or "ObservableCollection" && (member.Name is "Add" or "Clear")) return "void";
                if (collectionName is "List" or "ObservableCollection" && member.Name == "IndexOf") return "int";
                if (collectionName is "List" or "ObservableCollection" && member.Name == "Remove") return "bool";
                if (collectionName == "Dictionary" && member.Name == "Add") return "void";
                if (collectionName == "Dictionary" && (member.Name is "Remove" or "TryAdd" or "TryRemove" or "ContainsKey")) return "bool";
            }

            if (FindClassMethod(receiverType, member.Name) is { } method)
                return ResolveQualifiedTypeIdentity(method.ReturnType, _methodNamespaces.GetValueOrDefault(method));

            if (FindInterfaceMethod(receiverType, member.Name) is { } interfaceMethod)
                return ResolveQualifiedTypeIdentity(interfaceMethod.ReturnType, _methodNamespaces.GetValueOrDefault(interfaceMethod));

            var nativeMember = NativeTable.Find(receiverType, member.Name);
            if (nativeMember?.Kind == MemberKind.Method)
                return GetNativeReturnType(nativeMember.Read);
        }

        return null;
    }

    private static string? GetNativeReturnType(string nativeExpression)
    {
        var openParen = nativeExpression.IndexOf('(');
        var nativeName = openParen >= 0
            ? nativeExpression[..openParen].Trim()
            : nativeExpression.Trim();

        return NativeSigs.Map.TryGetValue(nativeName, out var native)
            ? native.ReturnType
            : null;
    }

    private string EmitExpr(Expr e) => e switch
    {
        _ when _unit.Folded.TryGetValue(e, out var literal) => EmitExpr(literal),
        NameExpr or MemberExpr when _unit.Targets.TryGetValue(e, out var group) =>
            group.Method.IsStatic
                ? $"{ResolveQualifiedClassLuaName(group.Owner)}.{group.LuaName}"
                : EmitBoundMethodGroup(e is MemberExpr member ? member.Object : new ThisExpr(), group.Method with { Name = group.LuaName }),
        NumExpr n => EmitNumber(n.Text),
        StrExpr s => $"\"{Esc(s.Text)}\"",
        NameOfExpr n => $"\"{Esc(GetNameOfIdentifier(n.Target))}\"",
        InterpolatedExpr interpolated => EmitInterpolated(interpolated),
        RawExpr r => Rawcode.Pack(r.Id).ToString(),
        BoolExpr b => b.Value ? "true" : "false",
        NullExpr => "nil",
        ThisExpr => "self",
        NameExpr n when ShouldEmitCurrentField(n.Name) => $"self.{n.Name}",
        NameExpr n when !_locals.ContainsKey(n.Name) && _classIdentity is not null &&
                        FindClassMethod(_classIdentity, n.Name) is { IsStatic: true } staticMethod =>
            $"{_classLuaSymbol ?? _className}.{staticMethod.Name}",
        NameExpr n when _classIdentity is not null &&
                        FindClassMethod(_classIdentity, n.Name) is { IsStatic: false } instanceMethod =>
            EmitBoundMethodGroup(new ThisExpr(), instanceMethod),
        NameExpr n when !_locals.ContainsKey(n.Name) && n.Name == _className => _classLuaSymbol ?? n.Name,
        NameExpr n => n.Name,

        UnaryExpr u when FindOperator(InferType(u.Inner), null, u.Op, [u.Inner]) is { } overload =>
            $"{GetQualifiedClassSymbol(_classNamespaces.GetValueOrDefault(overload.Owner, _namespaceName ?? string.Empty), GetShortTypeName(overload.Owner))}.{OperatorFunctionName(overload.Method)}({EmitExpr(u.Inner)})",

        UnaryExpr u when u.Op == "-" && _unit.Folded.ContainsKey(u.Inner) =>
            $"-({EmitExpr(u.Inner)})",

        UnaryExpr u when u.Op == "-" && u.Inner is NumExpr { Text: "2147483648" } =>
            "(-2147483647 - 1)",

        UnaryExpr u =>
            $"{(u.Op == "!" ? "not " : "-")}{EmitExpr(u.Inner)}",

        BinaryExpr b when FindOperator(InferType(b.Left), InferType(b.Right), b.Op, [b.Left, b.Right]) is { } overload =>
            $"{GetQualifiedClassSymbol(_classNamespaces.GetValueOrDefault(overload.Owner, _namespaceName ?? string.Empty), GetShortTypeName(overload.Owner))}.{OperatorFunctionName(overload.Method)}({EmitExpr(b.Left)}, {EmitExpr(b.Right)})",

        BinaryExpr b when b.Op == "+" && IsStringish(b) =>
            Concat(b.Left, b.Right),

        BinaryExpr b =>
            $"({EmitExpr(b.Left)} {Op(b.Op)} {EmitExpr(b.Right)})",

        IndexExpr ix => EmitIndex(ix),

        NewExpr n => NeedsWrites(n) ? EmitInitializedExpression(n) : EmitConstruction(n),

        MemberExpr m when _scalarReads.TryGetValue(m, out var scalar) => scalar,
        MemberExpr m => EmitMember(m),
        CallExpr c => InlineArithmetic(c) ?? EmitCall(c),
        LambdaExpr l => EmitLambda(_boundLambdas.GetValueOrDefault(l, l)),

        _ => throw new NotSupportedException(
            $"Unsupported expression node: {e.GetType().Name}")
    };

    private static string GetNameOfIdentifier(Expr target) => target switch
    {
        NameExpr name => name.Name,
        MemberExpr member => member.Name,
        _ => throw new NotSupportedException("nameof target must be an identifier or member access")
    };

    private bool NeedsWrites(NewExpr creation)
    {
        if (!creation.HasInitializer) return false;
        string type = _unit.CreationType(creation);
        return !type.EndsWith("[]", StringComparison.Ordinal) && !IsGenericType(type, "List");
    }

    private string EmitConstruction(NewExpr creation)
    {
        string type = _unit.CreationType(creation);
        if (type.Length == 0)
            throw new InvalidOperationException("Unbound new(). Run Checker.Check before emitting Lua.");
        bool list = IsGenericType(type, "List");
        if (list || type.EndsWith("[]", StringComparison.Ordinal))
        {
            if (creation.Elements.Count == 0) return "{}";
            // A Lua call in the last position can produce multiple values.
            // Force a single result and preserve null slots in Lists.
            string Item(ElementInitializer item)
            {
                string value = EmitExpr(item.Value);
                if (item.Value is NumExpr or BoolExpr or StrExpr or RawExpr) return value;
                return list ? $"{Runtime.Require("__collection_store")}({value})" : $"({value})";
            }
            return "({" + string.Join(", ", creation.Elements.Select(Item)) + "})";
        }
        if (IsGenericType(type, "ObservableCollection")) return EmitObservable();
        if (IsGenericType(type, "Queue")) return $"{Runtime.Require("__queue_new")}()";
        if (IsGenericType(type, "Stack")) return $"{Runtime.Require("__stack_new")}()";
        if (IsGenericType(type, "Dictionary")) return $"{Runtime.Require("__dictionary_new")}()";
        string args = string.Join(", ", creation.Args.Select(EmitExpr));
        if (NativeTable.Constructors.TryGetValue(type, out var ctor)) return $"{ctor}({args})";
        return $"{ResolveQualifiedClassLuaName(type)}.{_unit.Targets.GetValueOrDefault(creation)?.LuaName ?? "new"}({args})";
    }

    // Keep the new object private until all writes complete. Choose a temporary
    // that cannot capture an outer reference, including one inside a lambda.
    private (string Target, string[] Writes) InitializerWrites(NewExpr creation, string? local)
    {
        var values = creation.Initializers.Select(m => EmitExpr(m.Value)).ToArray();
        var elements = creation.Elements.Select(e => (
            Key: e.Key is null ? null : EmitExpr(e.Key), Value: EmitExpr(e.Value), e.IsIndexer)).ToArray();
        var expressions = values.Concat(elements.SelectMany(e => new[] { e.Key ?? "", e.Value }));
        bool Captures(string name) => _locals.ContainsKey(name) ||
            expressions.Any(value => System.Text.RegularExpressions.Regex.IsMatch(value, $@"\b{System.Text.RegularExpressions.Regex.Escape(name)}\b"));
        string target = local ?? "__jasssharp_init";
        if (Captures(target))
        {
            target = "__jasssharp_init";
            while (Captures(target)) target += "_";
        }
        var writes = creation.Initializers.Select((m, i) => $"{target}.{m.Name} = {values[i]}").ToList();
        foreach (var element in elements)
        {
            writes.Add(Definition(_unit.CreationType(creation)) switch
            {
                "ObservableCollection" => $"{target}:Add({element.Value})",
                "Queue" => $"{Runtime.Require("__queue_enqueue")}({target}, {element.Value})",
                "Stack" => $"{Runtime.Require("__stack_push")}({target}, {element.Value})",
                "Dictionary" => $"{Runtime.Require(element.IsIndexer ? "__dictionary_set" : "__dictionary_add")}({target}, {element.Key}, {element.Value})",
                _ => throw new InvalidOperationException("Unexpected collection initializer")
            });
        }
        return (target, writes.ToArray());
    }

    private void EmitInitializedLocal(NewExpr creation, string? local)
    {
        string construction = EmitConstruction(creation);
        var (target, writes) = InitializerWrites(creation, local);
        Line($"local {target} = {construction}");
        foreach (var write in writes) Line(write);
        if (local is null) Line($"return {target}");
        else if (target != local) Line($"local {local} = {target}");
    }

    // Only nested expression contexts need an immediately invoked function.
    // Passing the constructor result as the argument keeps it ahead of all writes.
    private string EmitInitializedExpression(NewExpr creation)
    {
        string construction = EmitConstruction(creation);
        var (target, writes) = InitializerWrites(creation, null);
        return $"(function({target}) {string.Join("; ", writes)}; return {target} end)({construction})";
    }

    private string EmitLambda(LambdaExpr l)
    {
        if (l.ExpressionBody is not null || l.Params.Any(p => p.Type.Length == 0))
            throw new InvalidOperationException($"Unbound lambda at {l.Line}:{l.Col}. Run Checker.Check before emitting Lua.");
        var saved = _locals;
        _locals = new Dictionary<string, string>(saved, StringComparer.Ordinal);
        foreach (var p in l.Params)
            _locals[p.Name] = ResolveQualifiedTypeIdentity(p.Type, _namespaceName);

        var lines = new List<string>();
        var oldLines = _lines;
        _lines = lines;

        var ps = string.Join(", ", l.Params.Select(p => p.Name));
        Line($"function({ps})");
        _indent++;
        EmitStmts(l.Body);
        _indent--;
        Line("end");

        _lines = oldLines;
        _locals = saved;

        return string.Join("\n" + new string(' ', _indent * 4), lines);
    }

    private static string NormalizeQualifiedTypeName(string typeName)
    {
        int separator = typeName.LastIndexOf('.');
        return separator <= 0 ? typeName : typeName[..separator].Replace('.', '_') + typeName[separator..];
    }

    private string ResolveQualifiedClassLuaName(string typeName, string? declaringNamespace = null)
    {
        string identity = ResolveQualifiedClassIdentity(Definition(typeName), declaringNamespace);
        if (!_classNamespaces.TryGetValue(identity, out var namespaceName))
            return typeName;
        // Always use the stable symbol. A module is emitted independently and cannot
        // know every other module that may later overwrite the legacy short Lua global.
        return GetQualifiedClassSymbol(namespaceName, GetShortTypeName(identity));
    }

    private string ResolveQualifiedClassIdentity(string typeName, string? declaringNamespace = null)
    {
        string normalized = NormalizeQualifiedTypeName(typeName);
        if (_qualifiedClasses.TryGetValue(normalized, out var qualifiedIdentity))
            return qualifiedIdentity;
        if (typeName.Contains('.', StringComparison.Ordinal))
            return normalized;

        string owner = declaringNamespace ?? _namespaceName ?? string.Empty;
        string localKey = NormalizeQualifiedTypeName(GetTypeIdentity(owner, typeName));
        if (_qualifiedClasses.TryGetValue(localKey, out var localIdentity))
            return localIdentity;

        var imported = (_namespaceUsings.GetValueOrDefault(owner) ?? [])
            .Select(ns => NormalizeQualifiedTypeName(GetTypeIdentity(ns, typeName)))
            .Where(_qualifiedClasses.ContainsKey)
            .Select(key => _qualifiedClasses[key])
            .Distinct(StringComparer.Ordinal).ToList();
        if (imported.Count == 1)
            return imported[0];

        var matches = _qualifiedClasses.Values
            .Where(identity => GetShortTypeName(identity) == typeName)
            .Distinct(StringComparer.Ordinal).ToList();
        return matches.Count == 1 ? matches[0] : typeName;
    }

    private string ResolveQualifiedInterfaceIdentity(string typeName, string? declaringNamespace = null)
    {
        string normalized = NormalizeQualifiedTypeName(typeName);
        if (_qualifiedInterfaces.TryGetValue(normalized, out var identity))
            return identity;
        if (typeName.Contains('.', StringComparison.Ordinal))
            return normalized;

        string owner = declaringNamespace ?? _namespaceName ?? string.Empty;
        string localKey = NormalizeQualifiedTypeName(GetTypeIdentity(owner, typeName));
        if (_qualifiedInterfaces.TryGetValue(localKey, out identity))
            return identity;

        var imported = (_namespaceUsings.GetValueOrDefault(owner) ?? [])
            .Select(ns => NormalizeQualifiedTypeName(GetTypeIdentity(ns, typeName)))
            .Where(_qualifiedInterfaces.ContainsKey)
            .Select(key => _qualifiedInterfaces[key])
            .Distinct(StringComparer.Ordinal).ToList();
        return imported.Count == 1 ? imported[0] : typeName;
    }

    private string ResolveQualifiedDelegateIdentity(string typeName, string? declaringNamespace = null)
    {
        string normalized = NormalizeQualifiedTypeName(typeName);
        if (_qualifiedDelegates.TryGetValue(normalized, out var identity))
            return identity;
        if (typeName.Contains(".", StringComparison.Ordinal))
            return normalized;

        string owner = declaringNamespace ?? _namespaceName ?? string.Empty;
        string localKey = NormalizeQualifiedTypeName(GetTypeIdentity(owner, typeName));
        if (_qualifiedDelegates.TryGetValue(localKey, out identity))
            return identity;

        var imported = (_namespaceUsings.GetValueOrDefault(owner) ?? [])
            .Select(ns => NormalizeQualifiedTypeName(GetTypeIdentity(ns, typeName)))
            .Where(_qualifiedDelegates.ContainsKey)
            .Select(key => _qualifiedDelegates[key])
            .Distinct(StringComparer.Ordinal).ToList();
        if (imported.Count == 1)
            return imported[0];

        var matches = _qualifiedDelegates.Values
            .Where(candidate => GetShortTypeName(candidate) == typeName)
            .Distinct(StringComparer.Ordinal).ToList();
        return matches.Count == 1 ? matches[0] : typeName;
    }

    private string ResolveQualifiedTypeIdentity(string typeName, string? declaringNamespace = null)
    {
        if (typeName.EndsWith("[]", StringComparison.Ordinal))
            return ResolveQualifiedTypeIdentity(typeName[..^2], declaringNamespace) + "[]";
        if (TryGetGenericArguments(typeName, out var genericName, out var arguments))
        {
            string definition = IsBuiltin(genericName) ? genericName : ResolveQualifiedClassIdentity(genericName, declaringNamespace);
            return definition + "<" + string.Join(",", arguments.Select(argument => ResolveQualifiedTypeIdentity(argument, declaringNamespace))) + ">";
        }
        if (_generics.IsParameter(_classIdentity, typeName)) return typeName;

        string delegateIdentity = ResolveQualifiedDelegateIdentity(typeName, declaringNamespace);
        if (delegateIdentity != typeName || _delegateDeclarations.ContainsKey(delegateIdentity))
            return delegateIdentity;
        string classIdentity = ResolveQualifiedClassIdentity(typeName, declaringNamespace);
        if (classIdentity != typeName || _classNamespaces.ContainsKey(classIdentity))
            return classIdentity;
        return ResolveQualifiedInterfaceIdentity(typeName, declaringNamespace);
    }

    private static string GetTypeIdentity(string namespaceName, string typeName) =>
        namespaceName.Replace('.', '_') + "." + typeName;

    private static string GetShortTypeName(string identity)
    {
        int separator = identity.LastIndexOf('.');
        return separator < 0 ? identity : identity[(separator + 1)..];
    }

    private static string GetQualifiedClassSymbol(string namespaceName, string className)
    {
        // Namespace names are normalized to underscore-separated identifiers by the parser.
        string normalizedNamespace = namespaceName.Replace('.', '_');
        string[] segments = string.IsNullOrEmpty(normalizedNamespace)
            ? [className]
            : [normalizedNamespace, className];
        return "__jasssharp_type_" + string.Join("_", segments.Select(segment =>
            segment.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) + "_" + segment));
    }

    private string EmitMember(MemberExpr m)
    {
        if (TryGetQualifiedName(m, out var qualifiedTypeMember))
        {
            int separator = qualifiedTypeMember.LastIndexOf('.');
            if (separator > 0 &&
                _qualifiedClasses.ContainsKey(NormalizeQualifiedTypeName(qualifiedTypeMember[..separator])))
                return ResolveQualifiedClassLuaName(qualifiedTypeMember[..separator]) + "." + qualifiedTypeMember[(separator + 1)..];
        }

        if (TryGetQualifiedName(m, out var qualifiedGlobal))
        {
            string normalizedGlobal = NormalizeQualifiedTypeName(qualifiedGlobal);
            if (_qualifiedRawcodeConstants.TryGetValue(normalizedGlobal, out var constantValue))
                return EmitExpr(constantValue);
            if (_qualifiedGlobals.TryGetValue(normalizedGlobal, out var resolvedGlobal))
                return resolvedGlobal;
            if (_qualifiedFunctions.TryGetValue(qualifiedGlobal, out var resolvedFunction))
                return resolvedFunction;
            if (_qualifiedFunctions.TryGetValue(normalizedGlobal, out resolvedFunction))
                return resolvedFunction;
        }

        if (TryGetQualifiedName(m, out var qualifiedEnumMember))
        {
            int memberSeparator = qualifiedEnumMember.LastIndexOf('.');
            int enumSeparator = qualifiedEnumMember.LastIndexOf('.', memberSeparator - 1);
            if (memberSeparator > 0 && enumSeparator > 0)
            {
                string namespaceName = qualifiedEnumMember[..enumSeparator].Replace('.', '_');
                string enumName = qualifiedEnumMember[(enumSeparator + 1)..memberSeparator];
                string memberName = qualifiedEnumMember[(memberSeparator + 1)..];
                if (_qualifiedEnums.TryGetValue(namespaceName + "." + enumName, out var qualifiedEnum) &&
                    qualifiedEnum.Members.Any(member => member.Name == memberName))
                    return $"{qualifiedEnum.Name}_{memberName}";
            }
        }
        var receiverType = RecvType(m.Object);
        var receiver = EmitExpr(m.Object);
        if (m.Name == "HandleId" && receiverType is not null &&
            Warcraft3TypeHierarchy.IsHandleType(receiverType))
            return $"GetHandleId({receiver})";
        if (m.Name == "Count" && receiverType is not null &&
            TryGetGenericArguments(receiverType, out var collectionName, out _))
        {
            return collectionName switch
            {
                "Queue" => $"{Runtime.Require("__queue_count")}({receiver})",
                "Stack" => $"#{receiver}._items",
                "Dictionary" => $"{receiver}._count",
                "List" => $"#{receiver}",
                _ => $"{receiver}.Count"
            };
        }

        if (m.Name == "Length" && (receiverType is null || (!TryGetClassField(receiverType, m.Name, out _) && InterfacePropertyType(receiverType, m.Name) is null)))
        {
            if (receiverType == "string")
                return $"utf8.len({receiver})";
            return $"#{receiver}";
        }

        // Enum.Member → Enum_Member
        if (m.Object is NameExpr ne && _enums.TryGetValue(ne.Name, out var en))
        {
            if (en.Members.Any(mem => mem.Name == m.Name))
                return $"{en.Name}_{m.Name}";
        }

        var rt = RecvType(m.Object);
        if (rt is not null && FindClassMethod(rt, m.Name) is { IsStatic: false } instanceMethod)
            return EmitBoundMethodGroup(m.Object, instanceMethod);
        if (rt is not null && FindInterfaceMethod(rt, m.Name) is { } interfaceMethod)
            return EmitBoundMethodGroup(m.Object, interfaceMethod);

        var prop = rt is null ? null : NativeTable.Find(rt, m.Name);
        var recv = EmitExpr(m.Object);
        if (prop?.Kind is MemberKind.GetSet or MemberKind.GetOnly)
            return Apply(prop.Read, recv, []);
        return $"{recv}.{m.Name}";
    }

    private string EmitCall(CallExpr c)
    {
        if (_unit.Targets.TryGetValue(c, out var selected))
        {
            string target = selected.Method.IsStatic
                ? ResolveQualifiedClassLuaName(selected.Owner) + "."
                : (c.Callee is MemberExpr receiver ? EmitExpr(receiver.Object) : "self") + ":";
            IEnumerable<Expr> arguments = selected.ExtensionCall
                ? c.Args.Prepend(((MemberExpr)c.Callee).Object)
                : c.Args;
            return $"{target}{selected.LuaName}({string.Join(", ", arguments.Select(EmitExpr))})";
        }
        // Fold literal FourCC values at compile time. Dynamic values keep the Warcraft Lua helper.
        if (c.Callee is NameExpr { Name: "FourCC" } &&
            c.Args is [StrExpr rawcode] &&
            rawcode.Text.Length == 4 &&
            rawcode.Text.All(char.IsAscii))
        {
            return Rawcode.Pack(rawcode.Text).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        // Built-in generic collection operations.
        if (c.Callee is MemberExpr collectionMember &&
            RecvType(collectionMember.Object) is { } collectionType &&
            TryGetGenericArguments(collectionType, out var collectionName, out _) &&
            collectionName is "ObservableCollection" or "List" or "Queue" or "Stack" or "Dictionary")
        {
            var collection = EmitExpr(collectionMember.Object);
            var args = c.Args.Select(EmitExpr).ToList();
            return collectionName switch
            {
                "ObservableCollection" => $"{collection}:{collectionMember.Name}({string.Join(", ", args)})",
                "List" => collectionMember.Name switch
                {
                    "Add" => $"table.insert({collection}, {Runtime.Require("__collection_store")}({args[0]}))",
                    "Remove" => $"{Runtime.Require("__list_remove")}({collection}, {args[0]})",
                    "IndexOf" => $"{Runtime.Require("__list_indexof")}({collection}, {args[0]})",
                    "Clear" => $"for __i = #{collection}, 1, -1 do {collection}[__i] = nil end",
                    _ => throw new NotSupportedException($"List.{collectionMember.Name}")
                },
                "Queue" => collectionMember.Name switch
                {
                    "Enqueue" => $"{Runtime.Require("__queue_enqueue")}({collection}, {args[0]})",
                    "Dequeue" => $"{Runtime.Require("__queue_dequeue")}({collection})",
                    "Peek" => $"{Runtime.Require("__queue_peek")}({collection})",
                    _ => throw new NotSupportedException($"Queue.{collectionMember.Name}")
                },
                "Stack" => collectionMember.Name switch
                {
                    "Push" => $"{Runtime.Require("__stack_push")}({collection}, {args[0]})",
                    "Pop" => $"{Runtime.Require("__stack_pop")}({collection})",
                    "Peek" => $"{Runtime.Require("__stack_peek")}({collection})",
                    _ => throw new NotSupportedException($"Stack.{collectionMember.Name}")
                },
                "Dictionary" => collectionMember.Name switch
                {
                    "Add" => $"{Runtime.Require("__dictionary_add")}({collection}, {args[0]}, {args[1]})",
                    "Remove" => $"{Runtime.Require("__dictionary_remove")}({collection}, {args[0]})",
                    "TryAdd" => $"{Runtime.Require("__dictionary_tryadd")}({collection}, {args[0]}, {args[1]})",
                    "TryRemove" => $"{Runtime.Require("__dictionary_tryremove")}({collection}, {args[0]})",
                    "ContainsKey" => $"{Runtime.Require("__dictionary_containskey")}({collection}, {args[0]})",
                    _ => throw new NotSupportedException($"Dictionary.{collectionMember.Name}")
                },
                _ => throw new NotSupportedException($"Collection {collectionName}")
            };
        }

        // ToString
        if (c.Callee is MemberExpr toStrMem && toStrMem.Name == "ToString" && c.Args.Count == 0)
        {
            if (toStrMem.Object is MemberExpr inner && inner.Object is NameExpr enName &&
                _enums.TryGetValue(enName.Name, out var en) &&
                en.Members.Any(m => m.Name == inner.Name))
            {
                return $"\"{inner.Name}\"";
            }

            var t = InferType(toStrMem.Object);
            if (t is not null && _enums.ContainsKey(t))
                return $"{t}_ToString({EmitExpr(toStrMem.Object)})";
        }

        // Print
        if (c.Callee is NameExpr id && id.Name == "Print")
        {
            var parts = c.Args
                .Select(argument => argument is StrExpr ? EmitExpr(argument) : ToStringExpr(argument))
                .ToList();
            var msg = parts.Count == 0 ? "\"\"" : string.Join(" .. ", parts);
            return $"{(_headless ? "print" : "BJDebugMsg")}({msg})";
        }

        return EmitNormalCall(c);
    }

    private string EmitNormalCall(CallExpr c)
    {
        if (c.Callee is MemberExpr qualifiedMember &&
            TryGetQualifiedName(qualifiedMember, out var qualifiedName))
        {
            int separator = qualifiedName.LastIndexOf('.');
            string symbolName = separator < 0
                ? qualifiedName
                : qualifiedName[..separator].Replace('.', '_') + qualifiedName[separator..];
            if (_qualifiedFunctions.TryGetValue(symbolName, out var resolvedFunction))
                return $"{resolvedFunction}({string.Join(", ", c.Args.Select(EmitExpr))})";
        }

        if (c.Callee is MemberExpr mem)
        {
            if (TryGetQualifiedName(mem.Object, out var staticOwnerName))
            {
                string staticOwnerIdentity = ResolveQualifiedClassIdentity(staticOwnerName);
                if (_classNamespaces.ContainsKey(staticOwnerIdentity) &&
                    FindClassMethod(staticOwnerIdentity, mem.Name) is { IsStatic: true })
                    return $"{ResolveQualifiedClassLuaName(staticOwnerIdentity)}.{mem.Name}({string.Join(", ", c.Args.Select(EmitExpr))})";
            }

            var rt = RecvType(mem.Object);
            var prop = rt is null ? null : NativeTable.Find(rt, mem.Name);
            var recv = EmitExpr(mem.Object);
            var args = c.Args.Select(EmitExpr).ToList();
            if (TryGetCallableSignature(InferMemberType(mem), out _, out _))
                return $"{recv}.{mem.Name}({string.Join(", ", args)})";
            if (prop?.Kind == MemberKind.Method) return Apply(prop.Read, recv, args);

            bool isDeclaredStaticMethod =
                rt is not null &&
                FindClassMethod(rt, mem.Name) is { IsStatic: true };

            if (isDeclaredStaticMethod ||
                (mem.Object is NameExpr staticOwner &&
                 !_locals.ContainsKey(staticOwner.Name) &&
                 CurrentFieldType(staticOwner.Name) is null))
                return $"{recv}.{mem.Name}({string.Join(", ", args)})";

            return $"{recv}:{mem.Name}({string.Join(", ", args)})";
        }
        if (c.Callee is NameExpr id)
        {
            var arguments = string.Join(", ", c.Args.Select(EmitExpr));
            if (CurrentFieldType(id.Name) is { } fieldType && TryGetCallableSignature(fieldType, out _, out _))
                return $"self.{id.Name}({arguments})";
            if (_className is not null &&
                FindClassMethod(_classIdentity ?? _className, id.Name) is { } classMethod)
            {
                return classMethod.IsStatic
                    ? $"{_classLuaSymbol ?? _className}.{id.Name}({arguments})"
                    : $"self:{id.Name}({arguments})";
            }

            return $"{id.Name}({arguments})";
        }
        return $"{EmitExpr(c.Callee)}({string.Join(", ", c.Args.Select(EmitExpr))})";
    }

    private static bool TryGetQualifiedName(Expr expression, out string name)
    {
        switch (expression)
        {
            case NameExpr identifier:
                name = identifier.Name;
                return true;
            case MemberExpr member when TryGetQualifiedName(member.Object, out var prefix):
                name = prefix + "." + member.Name;
                return true;
            default:
                name = string.Empty;
                return false;
        }
    }

    private string? RecvType(Expr obj) => obj switch
    {
        ThisExpr => _classIdentity,
        NameExpr n when _locals.TryGetValue(n.Name, out var t) => t,
        NameExpr n when CurrentFieldType(n.Name) is { } fieldType => fieldType,
        NewExpr n => ResolveQualifiedTypeIdentity(_unit.CreationType(n), _namespaceName),
        BinaryExpr b => InferBinaryType(b),
        UnaryExpr u => FindOperator(InferType(u.Inner), null, u.Op, [u.Inner]) is { } overload
            ? ResolveQualifiedTypeIdentity(overload.Method.ReturnType, _methodNamespaces.GetValueOrDefault(overload.Method))
            : InferType(u.Inner),
        MemberExpr m => InferMemberType(m),
        CallExpr c => InferCallType(c),
        IndexExpr ix => InferType(ix),
        _ => null,
    };

    private string EmitObservable()
    {
        _needsObservable = true;
        return "__jasssharp_observable()";
    }

    private string ObservableIndex(Expr index) => index is FromEndExpr reverse
        ? $"{EmitExpr(reverse.Inner)}, true" : $"{EmitExpr(index)}, false";

    private string EmitIndex(IndexExpr ix)
    {
        var obj = EmitExpr(ix.Object);
        if (obj == "{}") obj = "({})";
        var t = RecvType(ix.Object);

        // string
        if (t == "string")
        {
            if (ix.Index is FromEndExpr feStr)
            {
                var kStr = EmitExpr(feStr.Inner);
                return $"string.sub({obj}, -{kStr}, -{kStr})";
            }
            var idxStr = EmitExpr(ix.Index);
            return $"string.sub({obj}, {idxStr} + 1, {idxStr} + 1)";
        }

        if (t is not null && IsGenericType(t, "ObservableCollection"))
            return $"{obj}:get({ObservableIndex(ix.Index)})";

        // Dictionary keys are not zero-based sequence indices.
        if (t is not null && IsGenericType(t, "Dictionary"))
        {
            var key = EmitExpr(ix.Index);
            return $"{Runtime.Require("__collection_load")}({obj}._items[{key}])";
        }

        // An inline initializer may have side effects. Never emit it twice for ^n.
        if (ix.Object is NewExpr && ix.Index is FromEndExpr reverseIndex)
        {
            string access = $"{Runtime.Require("__collection_from_end")}({obj}, {EmitExpr(reverseIndex.Inner)})";
            return t is not null && IsGenericType(t, "List") ? $"{Runtime.Require("__collection_load")}({access})" : access;
        }

        // List uses a sentinel so null elements remain representable in Lua tables.
        if (t is not null && IsGenericType(t, "List"))
        {
            if (ix.Index is FromEndExpr listFromEnd)
            {
                var k = EmitExpr(listFromEnd.Inner);
                return $"{Runtime.Require("__collection_load")}({obj}[#{obj} - {k} + 1])";
            }
            var listIndex = EmitExpr(ix.Index);
            return $"{Runtime.Require("__collection_load")}({obj}[{listIndex} + 1])";
        }

        // array / List
        if (ix.Index is FromEndExpr fe)
        {
            var k = EmitExpr(fe.Inner);
            return $"{obj}[#{obj} - {k} + 1]";
        }
        var idx = EmitExpr(ix.Index);
        return $"{obj}[{idx} + 1]";
    }

    private string Apply(string tpl, string recv, List<string> args)
    {
        if (tpl.Contains('$') || tpl.Contains('#'))
        {
            int i = 0;
            string s = tpl.Replace("$", recv);
            var b = new System.Text.StringBuilder();

            foreach (char ch in s)
            {
                if (ch == '#')
                {
                    b.Append(
                        i < args.Count
                            ? args[i++]
                            : "nil");
                }
                else
                {
                    b.Append(ch);
                }
            }

            return b.ToString();
        }

        return $"{tpl}({string.Join(", ", new[] { recv }.Concat(args))})";
    }

    private bool TryGetCallableSignature(
        string? type,
        out List<string> parameterTypes,
        out string returnType)
    {
        parameterTypes = [];
        returnType = "void";
        if (type is null)
            return false;
        if (type == "Action")
            return true;
        string delegateIdentity = ResolveQualifiedDelegateIdentity(type, _namespaceName);
        if (_delegateDeclarations.TryGetValue(delegateIdentity, out var declaration))
        {
            string declarationNamespace = _delegateNamespaces.GetValueOrDefault(delegateIdentity, _namespaceName ?? string.Empty);
            parameterTypes = declaration.Params
                .Select(parameter => ResolveQualifiedTypeIdentity(parameter.Type, declarationNamespace))
                .ToList();
            returnType = ResolveQualifiedTypeIdentity(declaration.ReturnType, declarationNamespace);
            return true;
        }
        if (!TryGetGenericArguments(type, out var genericName, out var arguments))
            return false;
        if (genericName == "Action" && arguments.Count is >= 1 and <= 16)
        {
            parameterTypes = arguments;
            return true;
        }
        if (genericName == "Func" && arguments.Count is >= 1 and <= 17)
        {
            parameterTypes = arguments.Count == 1 ? [] : arguments.Take(arguments.Count - 1).ToList();
            returnType = ResolveQualifiedTypeIdentity(arguments[^1], _namespaceName);
            for (int index = 0; index < parameterTypes.Count; index++)
                parameterTypes[index] = ResolveQualifiedTypeIdentity(parameterTypes[index], _namespaceName);
            return true;
        }
        return false;
    }

    private static bool IsGenericType(string type, string name) =>
        TryGetGenericArguments(type, out var genericName, out _) && genericName == name;

    private static bool TryParseInt32Literal(string text, out int value)
    {
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) &&
            uint.TryParse(text.AsSpan(2), System.Globalization.NumberStyles.AllowHexSpecifier,
                System.Globalization.CultureInfo.InvariantCulture, out uint unsignedValue))
        {
            value = unchecked((int)unsignedValue);
            return true;
        }

        return int.TryParse(text, System.Globalization.NumberStyles.AllowLeadingSign,
            System.Globalization.CultureInfo.InvariantCulture, out value);
    }

    private static string EmitNumber(string text)
    {
        if (!text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ||
            !TryParseInt32Literal(text, out int value))
            return text;

        string emitted = value == int.MinValue
            ? "(-2147483647 - 1)"
            : "(" + value.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")";
        return emitted;
    }

    private string Op(string op) => op switch
    {
        "&&" => "and",
        "||" => "or",
        "!=" => "~=",
        "^" => "~",
        _ => op,
    };

    private static string Esc(string s) =>
        s.Replace("\\", "\\\\")
         .Replace("\"", "\\\"")
         .Replace("\n", "\\n")
         .Replace("\r", "\\r")
         .Replace("\t", "\\t");

    private void Line(string s) => _lines.Add(new string(' ', _indent * 4) + s);
}
