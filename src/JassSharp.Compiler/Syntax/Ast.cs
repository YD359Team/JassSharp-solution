namespace JassSharp.Syntax;

public abstract record Node;
public sealed record NsUnit(
    string Name,
    List<string> Usings,
    List<ConstDecl> Consts,
    List<ClassDecl> Classes,
    List<FnDecl> Functions,
    List<FieldDecl> Fields,
    List<EnumDecl> Enums,
    List<InterfaceDecl>? Interfaces = null,
    List<DelegateDecl>? Delegates = null) : Node
{
    // Keep contextual types separate from syntax so repeated checks see the original parameters.
    internal Dictionary<NewExpr, string> InferredCreations { get; } = new(ReferenceEqualityComparer.Instance);
    internal string CreationType(NewExpr creation) =>
        creation.Type.Length != 0 ? creation.Type : InferredCreations.GetValueOrDefault(creation, "");
    internal Dictionary<Expr, Expr> Folded { get; } = new(ReferenceEqualityComparer.Instance);
    internal Dictionary<Expr, BoundMember> Targets { get; } = new(ReferenceEqualityComparer.Instance);
    internal Dictionary<FnDecl, string> MethodNames { get; } = new(ReferenceEqualityComparer.Instance);
    internal Dictionary<FnDecl, int> Initializers { get; } = new(ReferenceEqualityComparer.Instance);
    internal HashSet<AssignStmt> Subscriptions { get; } = new(ReferenceEqualityComparer.Instance);
    internal Dictionary<LambdaExpr, LambdaExpr> BoundLambdas { get; } = new(ReferenceEqualityComparer.Instance);
}
internal sealed record BoundMember(string Owner, FnDecl Method, string LuaName, string Result, bool ExtensionCall = false);
public sealed record ConstructorInitializer(bool IsThis, List<Expr> Arguments, int Line, int Col);
public sealed record ConstDecl(string Type, string Name, Expr Value)
{
    public bool IsConstexpr { get; init; }
}
public sealed record FieldDecl(string Type, string Name, bool IsArray = false)
{
    public bool IsEvent { get; init; }
    public bool IsPrivate { get; init; }
    public bool IsStatic { get; init; }
    public PropertyDecl? Property { get; init; }
}
// Null bodies denote automatic accessors. A missing setter is distinct from an automatic one.
public sealed record PropertyDecl(List<Stmt>? Getter, List<Stmt>? Setter, bool HasSetter,
    bool PrivateSetter, int Line, int Col);
public sealed record ParamDecl(string Type, string Name)
{
    public bool IsReceiver { get; init; }
}
public sealed record ClassDecl(string Name, List<FieldDecl> Fields, FnDecl? Ctor, List<FnDecl> Methods, List<string>? BaseTypes = null)
{
    public bool IsReadOnlyStruct { get; init; }
    public List<FnDecl> AdditionalConstructors { get; init; } = [];
    public IEnumerable<FnDecl> Constructors => Ctor is null ? [] : AdditionalConstructors.Prepend(Ctor);
    public List<string> TypeParameters { get; init; } = [];
}
public sealed record InterfaceDecl(string Name, List<string> BaseInterfaces, List<FnDecl> Methods)
{
    public List<FieldDecl> Events { get; init; } = [];
    public List<FieldDecl> Properties { get; init; } = [];
}
public sealed record DelegateDecl(string ReturnType, string Name, List<ParamDecl> Params);
public sealed record EnumMember(string Name, Expr? Value);
public sealed record EnumDecl(string Name, List<EnumMember> Members);
public sealed record FnDecl(string ReturnType, string Name, List<ParamDecl> Params, List<Stmt> Body, HashSet<string> Attributes = null!, bool IsStatic = false, string? Operator = null, bool IsHook = false)
{
    public bool IsConstexpr { get; init; }
    public bool IsExtension => Params is [{ IsReceiver: true }, ..];
    public ConstructorInitializer? Initializer { get; init; }
}
public sealed record LambdaExpr(List<ParamDecl> Params, List<Stmt> Body, int Line = 1, int Col = 1) : Expr(Line, Col)
{
    public Expr? ExpressionBody { get; init; }
}

public abstract record Stmt;
public sealed record VarStmt(string Type, string Name, Expr? Init, int Line = 1, int Col = 1) : Stmt
{
    public bool IsConstexpr { get; init; }
}
public sealed record AssignStmt(Expr Target, Expr Value) : Stmt
{
    public bool IsAddOrRemove { get; init; }
}
public sealed record ExprStmt(Expr Expr) : Stmt;
public sealed record ReturnStmt(Expr? Expr) : Stmt;
public sealed record BreakStmt(int Line = 1, int Col = 1) : Stmt;
public sealed record ContinueStmt(int Line = 1, int Col = 1) : Stmt;
public sealed record IfStmt(Expr Cond, List<Stmt> Then, List<Stmt>? Else) : Stmt;
public sealed record WhileStmt(Expr Cond, List<Stmt> Body) : Stmt;
public sealed record DoWhileStmt(List<Stmt> Body, Expr Cond, int Line = 1, int Col = 1) : Stmt;
public sealed record RawLuaStmt(string Code, int Line = 1, int Col = 1) : Stmt;
public sealed record ForStmt(Stmt? Init, Expr? Cond, Stmt? Step, List<Stmt> Body) : Stmt;
public sealed record ForeachStmt(string Type, string Name, Expr Collection, List<Stmt> Body, int Line = 1, int Col = 1) : Stmt;

public abstract record Expr(int Line = 1, int Col = 1);
public sealed record NameExpr(string Name, int Line = 1, int Col = 1) : Expr(Line, Col);
public sealed record ThisExpr(int Line = 1, int Col = 1) : Expr(Line, Col);
public sealed record NumExpr(string Text, int Line = 1, int Col = 1) : Expr(Line, Col);
public sealed record StrExpr(string Text, int Line = 1, int Col = 1) : Expr(Line, Col);
public sealed record InterpolatedExpr(List<InterpolatedPart> Parts, int Line = 1, int Col = 1) : Expr(Line, Col);
public sealed record InterpolatedPart(string? Text, Expr? Expression)
{
    public static InterpolatedPart Literal(string text) => new(text, null);
    public static InterpolatedPart Value(Expr expression) => new(null, expression);
}
public sealed record RawExpr(string Id, int Line = 1, int Col = 1) : Expr(Line, Col);
public sealed record BoolExpr(bool Value, int Line = 1, int Col = 1) : Expr(Line, Col);
public sealed record NullExpr(int Line = 1, int Col = 1) : Expr(Line, Col);
public sealed record UnaryExpr(string Op, Expr Inner, int Line = 1, int Col = 1) : Expr(Line, Col);
public sealed record MemberExpr(Expr Object, string Name, int Line = 1, int Col = 1) : Expr(Line, Col);
public sealed record IndexExpr(Expr Object, Expr Index, int Line = 1, int Col = 1) : Expr(Line, Col);
public sealed record FromEndExpr(Expr Inner, int Line = 1, int Col = 1) : Expr(Line, Col);
public sealed record CallExpr(Expr Callee, List<Expr> Args, int Line = 1, int Col = 1) : Expr(Line, Col);
public sealed record NameOfExpr(Expr Target, int Line = 1, int Col = 1) : Expr(Line, Col);
public sealed record MemberInitializer(string Name, Expr Value, int Line, int Col);
public sealed record ElementInitializer(Expr Value, Expr? Key = null, bool IsIndexer = false);
// An empty Type denotes target-typed new(). The checker binds it per occurrence.
public sealed record NewExpr(string Type, List<Expr> Args, int Line = 1, int Col = 1) : Expr(Line, Col)
{
    public IReadOnlyList<ElementInitializer> Elements { get; init; } = [];
    public bool RequiresCollection { get; init; }
    public bool HasInitializer => Initializers.Count != 0 || Elements.Count != 0;
    public IReadOnlyList<MemberInitializer> Initializers { get; init; } = [];
}
public sealed record BinaryExpr(string Op, Expr Left, Expr Right, int Line = 1, int Col = 1) : Expr(Line, Col);
