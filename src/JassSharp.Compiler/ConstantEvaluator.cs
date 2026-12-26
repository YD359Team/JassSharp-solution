using System.Globalization;
using JassSharp.Runtime;
using JassSharp.Syntax;

namespace JassSharp;

// Evaluate only a closed set of syntax nodes. Never run Lua, natives or arbitrary user code.
internal sealed class ConstantEvaluator
{
    internal sealed class Error(Expr at, string message) : Exception("constexpr: " + message)
    {
        public Expr At { get; } = at;
    }

    private readonly NsUnit _unit;
    private readonly Dictionary<(string Namespace, string Name), ConstDecl> _values = [];
    private readonly Dictionary<(string Namespace, string Name), FnDecl> _functions = [];
    private readonly Dictionary<(string Namespace, string Name), FnDecl> _staticMethods = [];
    private readonly Dictionary<object, NsUnit> _owners = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<ConstDecl, object> _cache = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<object> _stack = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<CallExpr, FnDecl> _boundCalls = new(ReferenceEqualityComparer.Instance);
    private int _steps;
    public bool HasValues => _values.Count != 0;

    public ConstantEvaluator(NsUnit unit, IEnumerable<NsUnit> imports)
    {
        _unit = unit;
        foreach (var source in imports.Append(unit))
        {
            foreach (var value in source.Consts.Where(c => c.IsConstexpr))
            {
                _owners[value] = source;
                _values[(source.Name, value.Name)] = value;
            }
            foreach (var cls in source.Classes)
            foreach (var method in cls.Methods.Where(m => m.IsConstexpr))
            {
                _owners[method] = source;
                _staticMethods[(source.Name, cls.Name + "." + method.Name)] = method;
            }
            foreach (var fn in source.Functions.Where(f => f.IsConstexpr))
            {
                _owners[fn] = source;
                _functions[(source.Name, fn.Name)] = fn;
            }
        }
    }

    public void Validate(Action<int, int, string> report)
    {
        foreach (var cls in _unit.Classes)
        foreach (var method in cls.Methods.Where(m => m.IsConstexpr))
            if (cls.Methods.Count(m => m.Name == method.Name) > 1)
                report(1, 1, $"constexpr: перегрузка {cls.Name}.{method.Name} пока недоступна");

        foreach (var fn in _unit.Functions.Concat(_unit.Classes.SelectMany(c => c.Methods)).Where(f => f.IsConstexpr))
        {
            if (!Primitive(fn.ReturnType) ||
                fn.Params.Any(p => !Primitive(p.Type)) || fn.Attributes?.Contains("Trace") == true)
            {
                report(1, 1, $"constexpr: {fn.Name} требует простые типы и отсутствие Trace");
                continue;
            }
            try
            {
                _steps = 0;
                ValidateFunction(fn, new NameExpr(fn.Name));
            }
            catch (Error error) { report(error.At.Line, error.At.Col, error.Message); }
        }
        foreach (var value in _unit.Consts.Where(c => c.IsConstexpr))
        {
            try
            {
                _steps = 0;
                if (_unit.Consts.Count(c => c.Name == value.Name) > 1 || _unit.Fields.Any(f => f.Name == value.Name))
                    throw new Error(value.Value, $"повторное объявление {value.Name}");
                ValidateShape(value.Value, _unit, null);
                Read(value);
            }
            catch (Error error) { report(error.At.Line, error.At.Col, error.Message); }
        }
    }

    private static bool Primitive(string type) => type is "int" or "float" or "bool" or "string";

    private static T? Resolve<T>(Dictionary<(string Namespace, string Name), T> symbols, NsUnit scope, string name)
        where T : class
    {
        int dot = name.LastIndexOf('.');
        if (dot >= 0) return symbols.GetValueOrDefault((name[..dot].Replace('.', '_'), name[(dot + 1)..]));
        if (symbols.TryGetValue((scope.Name, name), out var own)) return own;
        T? found = null;
        foreach (var ns in scope.Usings)
        {
            if (!symbols.TryGetValue((ns, name), out var candidate)) continue;
            if (found is not null && !ReferenceEquals(found, candidate)) return null;
            found = candidate;
        }
        return found;
    }

    private FnDecl? ResolveFunction(NsUnit scope, string name)
    {
        if (Resolve(_functions, scope, name) is { } function) return function;
        int dot = name.LastIndexOf('.');
        if (dot < 0) return null;
        int ns = name.LastIndexOf('.', dot - 1);
        if (ns >= 0) return _staticMethods.GetValueOrDefault((name[..ns].Replace('.', '_'), name[(ns + 1)..]));
        if (_staticMethods.TryGetValue((scope.Name, name), out var own)) return own;
        FnDecl? found = null;
        foreach (var imported in scope.Usings)
        {
            if (!_staticMethods.TryGetValue((imported, name), out var candidate)) continue;
            if (found is not null && !ReferenceEquals(found, candidate)) return null;
            found = candidate;
        }
        return found;
    }

    private FnDecl? ResolveCall(NsUnit? scope, CallExpr call, out IReadOnlyList<Expr> arguments)
    {
        arguments = call.Args;
        // A checked call already has a unique target. Reuse it for local constexpr
        // values and for folding ordinary calls with constant arguments.
        if (scope is null || ReferenceEquals(scope, _unit) && _boundCalls.ContainsKey(call))
        {
            if (_unit.Targets.TryGetValue(call, out var binding) && binding.ExtensionCall)
                arguments = [((MemberExpr)call.Callee).Object, .. call.Args];
            return _boundCalls.GetValueOrDefault(call);
        }

        // Namespace initializers are evaluated before method bodies are bound.
        var root = call.Callee;
        while (root is MemberExpr part) root = part.Object;
        if (root is NameExpr && ResolveFunction(scope, Name(call.Callee)) is { } direct) return direct;
        if (call.Callee is not MemberExpr member) return null;
        FnDecl? match = null;
        foreach (var (key, method) in _staticMethods)
        {
            if (!method.IsExtension || method.Name != member.Name ||
                key.Namespace != scope.Name && !scope.Usings.Contains(key.Namespace)) continue;
            if (match is not null) throw new Error(call, $"неоднозначный метод {member.Name}, укажите класс");
            match = method;
        }
        if (match is not null) arguments = [member.Object, .. call.Args];
        return match;
    }

    private static string Name(Expr e) => e switch
    {
        NameExpr id => id.Name,
        MemberExpr m => Name(m.Object) + "." + m.Name,
        _ => throw new Error(e, "ожидалось имя")
    };

    private void ValidateFunction(FnDecl fn, Expr at)
    {
        Enter(fn, at);
        try
        {
            if (!ValidateBlock(fn.Body, fn, at, 0))
                throw new Error(at, $"{fn.Name} требует return на всех путях выполнения");
        }
        finally { _stack.Remove(fn); }
    }

    // Validate every branch, even for conditions that are always false. A block
    // can fall through to a later return in the enclosing function.
    private bool ValidateBlock(List<Stmt> statements, FnDecl fn, Expr at, int depth)
    {
        if (depth > 64) throw new Error(at, "превышена глубина вычислений");
        bool returns = false;
        foreach (var statement in statements)
        {
            if (returns) throw new Error(at, "недостижимый код после return");
            switch (statement)
            {
                case ReturnStmt { Expr: { } result }:
                    ValidateShape(result, _owners[fn], fn);
                    returns = true;
                    break;
                case IfStmt branch:
                    ValidateShape(branch.Cond, _owners[fn], fn);
                    bool thenReturns = ValidateBlock(branch.Then, fn, branch.Cond, depth + 1);
                    bool elseReturns = branch.Else is not null &&
                        ValidateBlock(branch.Else, fn, branch.Cond, depth + 1);
                    returns = thenReturns && elseReturns;
                    break;
                default:
                    throw new Error(at, $"{fn.Name} допускает только if, else и return");
            }
        }
        return returns;
    }

    // Inspect both sides of short-circuit operators for purity, but execute only the selected branch.
    private void ValidateShape(Expr e, NsUnit scope, FnDecl? fn)
    {
        Tick(e);
        switch (e)
        {
            case NumExpr or StrExpr or RawExpr or BoolExpr or NameOfExpr:
                return;
            case NameExpr or MemberExpr:
                string name = Name(e);
                if (fn?.Params.Any(p => p.Name == name) == true || Resolve(_values, scope, name) is not null) return;
                throw new Error(e, $"значение {name} неизвестно при компиляции");
            case UnaryExpr u:
                ValidateShape(u.Inner, scope, fn);
                return;
            case BinaryExpr b:
                ValidateShape(b.Left, scope, fn);
                ValidateShape(b.Right, scope, fn);
                return;
            case CallExpr c when ResolveCall(scope, c, out var arguments) is { } target:
                foreach (var arg in arguments) ValidateShape(arg, scope, fn);
                ValidateFunction(target, e);
                return;
            default:
                throw new Error(e, "выражение требует выполнения во время работы программы");
        }
    }

    public bool TryBind(Expr e, string name)
    {
        var value = Resolve(_values, _unit, name);
        if (value is null) return false;
        try
        {
            _steps = 0;
            _unit.Folded[e] = Literal(Read(value), e);
            return true;
        }
        catch (Error) { return false; } // Reported at the declaration.
    }

    public void TryFold(CallExpr call, FnDecl fn)
    {
        _boundCalls[call] = fn;
        _steps = 0;
        try { _unit.Folded[call] = Literal(Eval(call, null, null), call); }
        catch (Error) { /* A regular call may have runtime arguments. */ }
    }

    public Expr Require(Expr expression, string type)
    {
        _steps = 0;
        return Literal(ConvertValue(Eval(expression, null, null), type, expression), expression);
    }

    private void Tick(Expr e)
    {
        if (++_steps > 4096) throw new Error(e, "превышен лимит вычислений");
    }

    private void Enter(object declaration, Expr e)
    {
        if (_stack.Count >= 64) throw new Error(e, "превышена глубина вычислений");
        if (!_stack.Add(declaration)) throw new Error(e, "цикл зависимостей");
    }

    private object Read(ConstDecl value)
    {
        if (_cache.TryGetValue(value, out var cached)) return cached;
        Enter(value, value.Value);
        try
        {
            var result = Eval(value.Value, _owners[value], null);
            return _cache[value] = ConvertValue(result, value.Type, value.Value);
        }
        finally { _stack.Remove(value); }
    }

    // Select a return expression without evaluating any unselected branch.
    private Expr? SelectReturn(List<Stmt> statements, NsUnit scope, Dictionary<string, object> args, Expr at, int depth)
    {
        if (depth > 64) throw new Error(at, "превышена глубина вычислений");
        foreach (var statement in statements)
        {
            if (statement is ReturnStmt { Expr: { } result }) return result;
            if (statement is not IfStmt branch) throw new Error(at, "ожидалось if или return");
            if (Eval(branch.Cond, scope, args) is not bool condition)
                throw new Error(branch.Cond, "условие if должно иметь тип bool");
            var body = condition ? branch.Then : branch.Else;
            if (body is not null && SelectReturn(body, scope, args, branch.Cond, depth + 1) is { } selected)
                return selected;
        }
        return null;
    }

    // A null scope denotes an ordinary call site. Only references already bound by
    // the checker may be substituted there, so lexical shadowing is preserved.
    private object Eval(Expr e, NsUnit? scope, Dictionary<string, object>? args)
    {
        Tick(e);
        if (scope is null && _unit.Folded.TryGetValue(e, out var literal)) e = literal;
        try
        {
            switch (e)
            {
                case NumExpr n when n.Text.StartsWith("0x", StringComparison.OrdinalIgnoreCase):
                    return unchecked((int)uint.Parse(n.Text.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                case NumExpr n when n.Text.IndexOfAny(['.', 'e', 'E']) >= 0:
                    return Finite(double.Parse(n.Text, CultureInfo.InvariantCulture), e);
                case NumExpr n: return int.Parse(n.Text, CultureInfo.InvariantCulture);
                case BoolExpr b: return b.Value;
                case StrExpr s: return s.Text;
                case RawExpr r: return Rawcode.Pack(r.Id);
                case NameOfExpr n: return Name(n.Target).Split('.')[^1];
                case NameExpr or MemberExpr when scope is not null:
                    string name = Name(e);
                    if (args is not null && args.TryGetValue(name, out var parameter)) return parameter;
                    if (Resolve(_values, scope, name) is { } value) return Read(value);
                    break;
                case UnaryExpr { Op: "-", Inner: NumExpr { Text: "2147483648" } }: return int.MinValue;
                case UnaryExpr u:
                    return (u.Op, Eval(u.Inner, scope, args)) switch
                    {
                        ("-", int n) => checked(-n),
                        ("-", double n) => -n,
                        ("!", bool flag) => !flag,
                        _ => throw new Error(e, "недопустимый унарный оператор")
                    };
                case BinaryExpr b:
                    var left = Eval(b.Left, scope, args);
                    if (left is false && b.Op is "&&" or "and") return false;
                    if (left is true && b.Op is "||" or "or") return true;
                    return Binary(b, left, Eval(b.Right, scope, args));
                case CallExpr call:
                    var fn = ResolveCall(scope, call, out var arguments);
                    if (fn is null || fn.Params.Count != arguments.Count ||
                        fn.Attributes?.Contains("Trace") == true) break;
                    var locals = new Dictionary<string, object>(StringComparer.Ordinal);
                    for (int i = 0; i < arguments.Count; i++)
                    {
                        var p = fn.Params[i];
                        locals[p.Name] = ConvertValue(Eval(arguments[i], scope, args), p.Type, arguments[i]);
                    }
                    Enter(fn, call);
                    try
                    {
                        var body = SelectReturn(fn.Body, _owners[fn], locals, call, 0)
                            ?? throw new Error(call, $"{fn.Name} требует return");
                        return ConvertValue(Eval(body, _owners[fn], locals), fn.ReturnType, call);
                    }
                    finally { _stack.Remove(fn); }
            }
        }
        catch (OverflowException) { throw new Error(e, "переполнение int"); }
        catch (FormatException) { throw new Error(e, "некорректное число"); }
        throw new Error(e, "значение неизвестно при компиляции");
    }

    private static object ConvertValue(object value, string type, Expr at) => (type, value) switch
    {
        ("float", int i) => (double)i,
        ("int", int) or ("float", double) or ("string", string) or ("bool", bool) => value,
        _ => throw new Error(at, $"ожидался тип {type}")
    };

    private static double Finite(double value, Expr e) =>
        double.IsFinite(value) ? value : throw new Error(e, "нечисловой или бесконечный результат");

    private static object Binary(BinaryExpr b, object left, object right)
    {
        string op = b.Op;
        if (left is int or double && right is int or double)
        {
            double x = Convert.ToDouble(left), y = Convert.ToDouble(right);
            if (op is "/" or "%" && y == 0) throw new Error(b, "деление на ноль");
            if (left is int a && right is int d)
            {
                switch (op)
                {
                    case "+": return checked(a + d);
                    case "-": return checked(a - d);
                    case "*": return checked(a * d);
                    case "/":
                        if ((long)a % d != 0) throw new Error(b, "для дробного деления укажите float");
                        return checked((int)((long)a / d));
                    case "%": return (int)(((long)a % d + d) % d);
                    case "&": return a & d;
                    case "|": return a | d;
                    case "^": return a ^ d;
                    case "<<" when d is >= 0 and < 32: return checked((int)((long)a << d));
                    case ">>" when d is >= 0 and < 32 && a >= 0: return a >> d;
                }
            }
            return op switch
            {
                "+" => Finite(x + y, b), "-" => Finite(x - y, b), "*" => Finite(x * y, b),
                "/" => Finite(x / y, b), "==" => x == y, "!=" => x != y,
                "<" => x < y, "<=" => x <= y, ">" => x > y, ">=" => x >= y,
                _ => throw new Error(b, $"оператор {op} недоступен для этих чисел")
            };
        }
        if (left is string s && right is string t && op == "+")
        {
            if (s.Length + t.Length > 65536) throw new Error(b, "слишком длинная строка");
            return s + t;
        }
        if (left is bool p && right is bool q)
        {
            if (op is "&&" or "and") return p && q;
            if (op is "||" or "or") return p || q;
        }
        if (op == "==") return Equals(left, right);
        if (op == "!=") return !Equals(left, right);
        throw new Error(b, $"оператор {op} недоступен для этих значений");
    }

    private static Expr Literal(object value, Expr at) => value switch
    {
        int i => new NumExpr(i.ToString(CultureInfo.InvariantCulture), at.Line, at.Col),
        double n => new NumExpr(FloatText(n), at.Line, at.Col),
        bool flag => new BoolExpr(flag, at.Line, at.Col),
        string text => new StrExpr(text, at.Line, at.Col),
        _ => throw new Error(at, "неподдерживаемое значение")
    };

    private static string FloatText(double n)
    {
        string text = n.ToString("R", CultureInfo.InvariantCulture);
        return text.IndexOfAny(['.', 'E']) < 0 ? text + ".0" : text;
    }
}
