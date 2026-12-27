namespace JassSharp.Syntax;

public sealed class Parser(List<Token> tokens)
{
    private int _i;
    private int _secondGenericClose = -1;
    private List<string>? _classTypeParameters;
    private Token Peek => _i == _secondGenericClose
        ? tokens[_i] with { Text = ">", Col = tokens[_i].Col + 1 }
        : tokens[_i];

    public NsUnit ParseNamespace()
    {
        EatId("namespace");
        var name = Eat(TokKind.Id).Text;
        while (Accept(".")) name += "_" + Eat(TokKind.Id).Text;
        Expect("{");
        var usings = new List<string>();
        var fields = new List<FieldDecl>();
        var interfaces = new List<InterfaceDecl>();
        var delegates = new List<DelegateDecl>();
        var ns = new NsUnit(name, usings, [], [], [], fields, [], interfaces, delegates);
        while (!Accept("}"))
        {
            if (Peek.Kind == TokKind.Eof) throw new ParseException("незакрытый namespace", Peek.Line, Peek.Col);
            if (CheckId("using"))
            {
                Eat(TokKind.Id);
                var mod = Eat(TokKind.Id).Text;
                while (Accept(".")) mod += "_" + Eat(TokKind.Id).Text;
                Accept(";");
                usings.Add(mod);
                continue;
            }
            var attrs = ParseAttributes();
            SkipVis();
            if (AcceptId("constexpr"))
            {
                string type = ParseTypeName();
                var symbol = Eat(TokKind.Id);
                if (Accept("("))
                {
                    var parameters = ParseParams();
                    Expect(")");
                    ns.Functions.Add(new FnDecl(type, symbol.Text, parameters, ParseMethodBody(type), attrs)
                        { IsConstexpr = true });
                }
                else
                    ns.Consts.Add(new ConstDecl(type, symbol.Text, AfterEq()) { IsConstexpr = true });
                continue;
            }
            bool isHook = AcceptId("hook");
            if (isHook && (CheckId("const") || CheckId("class") || CheckId("interface") || CheckId("enum") || CheckId("delegate")))
                throw new ParseException("модификатор hook применим только к глобальным функциям", Peek.Line, Peek.Col);
            if (CheckId("delegate"))
            {
                Eat(TokKind.Id);
                string returnType = ParseTypeName();
                string delegateName = Eat(TokKind.Id).Text;
                Expect("(");
                var parameters = ParseParams();
                Expect(")");
                Expect(";");
                delegates.Add(new DelegateDecl(returnType, delegateName, parameters));
            }
            else if (CheckId("const"))
            {
                Eat(TokKind.Id);
                ns.Consts.Add(new ConstDecl(Eat(TokKind.Id).Text, Eat(TokKind.Id).Text, AfterEq()));
            }
            else if (AcceptId("readonly"))
            {
                EatId("struct");
                ns.Classes.Add(ParseClass(attrs, readOnly: true));
            }
            else if (CheckId("struct"))
                throw new ParseException("для структуры используйте readonly struct", Peek.Line, Peek.Col);
            else if (CheckId("class"))
            {
                Eat(TokKind.Id);
                ns.Classes.Add(ParseClass(attrs));
            }
            else if (CheckId("interface"))
            {
                Eat(TokKind.Id);
                interfaces.Add(ParseInterface());
            }
            else if (CheckId("enum"))
            {
                Eat(TokKind.Id);
                ns.Enums.Add(ParseEnum());
            }
            else
            {
                string typeName = ParseTypeName();
                var isArray = typeName.EndsWith("[]", StringComparison.Ordinal);
                var id = Eat(TokKind.Id).Text;
                if (Accept("("))
                {
                    var ps = ParseParams();
                    Expect(")");
                    ns.Functions.Add(new FnDecl(typeName, id, ps, ParseMethodBody(typeName), attrs, IsHook: isHook));
                }
                else
                {
                    if (isHook)
                        throw new ParseException("модификатор hook применим только к глобальным функциям", Peek.Line, Peek.Col);
                    Accept(";");
                    fields.Add(new FieldDecl(typeName, id, isArray));
                }
            }
        }
        return ns;
    }

    private bool AcceptId(string id)
    {
        if (!CheckId(id)) return false;
        Eat(TokKind.Id);
        return true;
    }

    private HashSet<string> ParseAttributes()
    {
        var attrs = new HashSet<string>(StringComparer.Ordinal);
        while (Accept("["))
        {
            var id = Eat(TokKind.Id).Text;
            attrs.Add(id);
            Expect("]");
        }
        return attrs;
    }

    private Expr AfterEq()
    {
        Expect("=");
        var e = ParseExpr();
        Accept(";");
        return e;
    }

    private ClassDecl ParseClass(HashSet<string> classAttrs, bool readOnly = false)
    {
        var name = Eat(TokKind.Id).Text;
        var typeParameters = new List<string>();
        if (Accept("<"))
        {
            if (GenericTypes.IsBuiltin(name))
                throw new ParseException($"имя {name} занято встроенным типом", Peek.Line, Peek.Col);
            do
            {
                var parameter = Eat(TokKind.Id);
                if (parameter.Text == name || typeParameters.Contains(parameter.Text) ||
                    TypeNames.Contains(parameter.Text) || GenericTypes.IsBuiltin(parameter.Text))
                    throw new ParseException($"недопустимый или повторный параметр типа {parameter.Text}", parameter.Line, parameter.Col);
                typeParameters.Add(parameter.Text);
            }
            while (Accept(","));
            Expect(">");
        }
        _classTypeParameters = typeParameters;
        var fields = new List<FieldDecl>();
        var methods = new List<FnDecl>();
        var constructors = new List<FnDecl>();
        bool positional = readOnly && Accept("(");
        if (positional)
        {
            var parameters = new List<ParamDecl>();
            var assignments = new List<Stmt>();
            if (!Check(")"))
            {
                do
                {
                    string type = ParseTypeName();
                    var field = Eat(TokKind.Id);
                    fields.Add(ReadOnlyField(type, field));
                    parameters.Add(new ParamDecl(type, field.Text));
                    assignments.Add(new AssignStmt(
                        new MemberExpr(new ThisExpr(field.Line, field.Col), field.Text, field.Line, field.Col),
                        new NameExpr(field.Text, field.Line, field.Col)));
                }
                while (Accept(","));
            }
            Expect(")");
            constructors.Add(new FnDecl(name, "create", parameters, assignments));
        }
        var baseTypes = new List<string>();
        if (Accept(":"))
        {
            do
            {
                baseTypes.Add(ParseTypeName());
            }
            while (Accept(","));
        }
        bool hasBody = !positional || !Accept(";");
        if (hasBody) Expect("{");
        while (hasBody && !Accept("}"))
        {
            if (Peek.Kind == TokKind.Eof) throw new ParseException($"незакрытый class {name}", Peek.Line, Peek.Col);
            var attrs = ParseAttributes();
            bool isPrivate = CheckId("private");
            bool hasVisibilityModifier = CheckId("public") || isPrivate;
            SkipVis();
            bool isStatic = false;
            if (CheckId("static"))
            {
                Eat(TokKind.Id);
                isStatic = true;
            }
            if (readOnly && Check("~"))
                throw new ParseException("readonly struct не может иметь деструктор", Peek.Line, Peek.Col);
            if (TryParseEvent(fields, isStatic)) continue;
            if (CheckId(name) && _i + 1 < tokens.Count && tokens[_i + 1].Text == "(")
            {
                Eat(TokKind.Id);
                Expect("(");
                var ps = ParseParams();
                Expect(")");
                if (isStatic) throw new ParseException("static-конструкторы не поддерживаются", Peek.Line, Peek.Col);
                ConstructorInitializer? initializer = null;
                if (Accept(":"))
                {
                    var target = Eat(TokKind.Id);
                    if (target.Text is not ("this" or "base"))
                        throw new ParseException("ожидалось this(...) или base(...)", target.Line, target.Col);
                    Expect("(");
                    initializer = new ConstructorInitializer(target.Text == "this", ParseArguments(), target.Line, target.Col);
                }
                Expect("{");
                constructors.Add(new FnDecl(name, "create", ps, ParseBlock(), attrs) { Initializer = initializer });
                continue;
            }
            if (Accept("~"))
            {
                var destructorName = Eat(TokKind.Id);
                if (destructorName.Text != name)
                    throw new ParseException($"деструктор должен называться ~{name}", destructorName.Line, destructorName.Col);
                if (isStatic)
                    throw new ParseException("деструктор не может быть static", destructorName.Line, destructorName.Col);
                if (hasVisibilityModifier)
                    throw new ParseException("деструктор не может иметь модификатор доступа", destructorName.Line, destructorName.Col);
                Expect("(");
                Expect(")");
                Expect("{");
                if (methods.Any(method => method.Name == "Dispose" && method.Operator is null))
                    throw new ParseException($"класс {name} уже объявляет Dispose()", destructorName.Line, destructorName.Col);
                methods.Add(new FnDecl("void", "Dispose", [], ParseBlock(), attrs));
                continue;
            }
            bool constexpr = AcceptId("constexpr");
            if (constexpr && (!isStatic || typeParameters.Count != 0))
                throw new ParseException("constexpr требует статический метод необобщённого класса", Peek.Line, Peek.Col);
            var type = ParseTypeName();
            var isArray = type.EndsWith("[]", StringComparison.Ordinal);
            if (constexpr && (CheckId("operator") || _i + 1 >= tokens.Count || tokens[_i + 1].Text != "("))
                throw new ParseException("constexpr ожидает метод", Peek.Line, Peek.Col);
            if (CheckId("operator"))
            {
                Eat(TokKind.Id);
                var opToken = Eat(TokKind.Sym);
                if (opToken.Text is not ("+" or "-" or "*" or "/" or "%" or "==" or "!=" or "<" or ">" or "<=" or ">="))
                    throw new ParseException($"оператор {opToken.Text} нельзя перегрузить", opToken.Line, opToken.Col);
                Expect("(");
                var operatorParams = ParseParams();
                Expect(")");
                methods.Add(new FnDecl(type, "__operator_" + OperatorIdentifier(opToken.Text), operatorParams, ParseMethodBody(type), attrs, isStatic, opToken.Text));
                continue;
            }
            var memberToken = Eat(TokKind.Id);
            var id = memberToken.Text;
            if (id == "Dispose" && methods.Any(method => method.Name == "Dispose" && method.Operator is null))
                throw new ParseException($"класс {name} уже объявляет Dispose()", memberToken.Line, memberToken.Col);
            if (Accept("("))
            {
                var ps = ParseParams(allowReceiver: isStatic && typeParameters.Count == 0);
                Expect(")");
                methods.Add(new FnDecl(type, id, ps, ParseMethodBody(type), attrs, isStatic) { IsConstexpr = constexpr });
            }
            else if (Check("{") || Check("=>"))
            {
                if (isStatic)
                    throw new ParseException("static-свойства не поддерживаются", memberToken.Line, memberToken.Col);
                fields.Add(ParseProperty(type, memberToken) with { IsPrivate = isPrivate });
            }
            else
            {
                Accept(";");
                if (readOnly && isStatic)
                    throw new ParseException("static-поля readonly struct не поддерживаются", memberToken.Line, memberToken.Col);
                var field = readOnly ? ReadOnlyField(type, memberToken) : new FieldDecl(type, id, isArray);
                fields.Add(field with { IsPrivate = isPrivate, IsStatic = isStatic });
            }
        }
        _classTypeParameters = null;
        // Preserve the parameterless Lua entry point even if it is declared last.
        var ordered = constructors.OrderBy(c => c.Params.Count == 0 ? 0 : 1).ToList();
        return new ClassDecl(name, fields, ordered.FirstOrDefault(), methods, baseTypes)
        {
            IsReadOnlyStruct = readOnly,
            TypeParameters = typeParameters,
            AdditionalConstructors = ordered.Skip(1).ToList()
        };
    }

    // A stored member follows the same write rules as a get-only auto-property.
    private static FieldDecl ReadOnlyField(string type, Token name) =>
        new(type, name.Text, type.EndsWith("[]", StringComparison.Ordinal))
        {
            Property = new PropertyDecl(null, null, false, false, name.Line, name.Col)
        };

    private FieldDecl ParseProperty(string type, Token name, bool contract = false)
    {
        List<Stmt>? getter = null, setter = null;
        bool hasGetter = false, hasSetter = false, privateSetter = false;
        if (!contract && Check("=>"))
        {
            getter = ParseMethodBody(type);
            hasGetter = true;
        }
        else
        {
            Expect("{");
            while (!Accept("}"))
            {
                var start = Peek;
                bool restricted = AcceptId("private");
                if (!restricted && !hasGetter && AcceptId("get"))
                {
                    hasGetter = true;
                    if (!Accept(";"))
                    {
                        if (contract) throw new ParseException("interface: ожидалось get;", start.Line, start.Col);
                        getter = ParseMethodBody(type);
                    }
                }
                else if (!hasSetter && !(contract && restricted) && AcceptId("set"))
                {
                    hasSetter = true;
                    privateSetter = restricted;
                    if (!Accept(";"))
                    {
                        if (contract) throw new ParseException("interface: ожидалось set;", start.Line, start.Col);
                        if (Accept("=>"))
                        {
                            var statement = ParseStmt();
                            if (statement is not (AssignStmt or ExprStmt { Expr: CallExpr }))
                                throw new ParseException("set => ожидает присваивание или вызов", start.Line, start.Col);
                            setter = [statement];
                        }
                        else
                        {
                            Expect("{");
                            setter = ParseBlock();
                        }
                    }
                }
                else throw new ParseException("свойство: ожидался неповторяющийся get или set", start.Line, start.Col);
            }
        }
        if (!hasGetter)
            throw new ParseException($"свойство {name.Text} требует get", name.Line, name.Col);
        if (hasSetter && (getter is null) != (setter is null))
            throw new ParseException("get и set должны оба иметь тело или оба быть автоматическими", name.Line, name.Col);
        return new FieldDecl(type, name.Text, type.EndsWith("[]", StringComparison.Ordinal))
        {
            Property = new PropertyDecl(getter, setter, hasSetter, privateSetter, name.Line, name.Col)
        };
    }

    private List<Stmt> ParseMethodBody(string returnType)
    {
        if (Accept("=>"))
        {
            var expression = ParseExpr();
            Expect(";");
            return returnType == "void"
                ? [new ExprStmt(expression)]
                : [new ReturnStmt(expression)];
        }

        Expect("{");
        return ParseBlock();
    }

    private bool TryParseEvent(List<FieldDecl> fields, bool isStatic)
    {
        // "event" also names a native Warcraft handle, e.g. event RegisterEvent(...).
        if (CheckId("event") && _i + 2 < tokens.Count && tokens[_i + 1].Kind == TokKind.Id &&
            (tokens[_i + 2].Kind == TokKind.Id || tokens[_i + 2].Text is "<" or "."))
        {
            var keyword = Eat(TokKind.Id);
            if (isStatic)
                throw new ParseException("static event не поддерживается", keyword.Line, keyword.Col);
            var handler = ParseTypeName();
            var eventName = Eat(TokKind.Id);
            Expect(";");
            fields.Add(new FieldDecl(handler, eventName.Text) { IsEvent = true });
            return true;
        }
        return false;
    }

    private InterfaceDecl ParseInterface()
    {
        var name = Eat(TokKind.Id).Text;
        var baseInterfaces = new List<string>();
        if (Accept(":"))
        {
            do
            {
                baseInterfaces.Add(ParseTypeName());
            }
            while (Accept(","));
        }

        Expect("{");
        var methods = new List<FnDecl>();
        var events = new List<FieldDecl>();
        var properties = new List<FieldDecl>();
        while (!Accept("}"))
        {
            if (Peek.Kind == TokKind.Eof)
                throw new ParseException($"незакрытый interface {name}", Peek.Line, Peek.Col);

            SkipVis();
            if (TryParseEvent(events, false)) continue;
            string returnType = ParseTypeName();
            var member = Eat(TokKind.Id);
            if (Check("{"))
            {
                properties.Add(ParseProperty(returnType, member, contract: true));
                continue;
            }
            string methodName = member.Text;
            Expect("(");
            var parameters = ParseParams();
            Expect(")");
            Expect(";");
            methods.Add(new FnDecl(returnType, methodName, parameters, []));
        }

        return new InterfaceDecl(name, baseInterfaces, methods) { Events = events, Properties = properties };
    }

    private static string OperatorIdentifier(string op) => op switch
    {
        "+" => "Add", "-" => "Subtract", "*" => "Multiply", "/" => "Divide", "%" => "Modulo",
        "==" => "Equal", "!=" => "NotEqual", "<" => "LessThan", ">" => "GreaterThan",
        "<=" => "LessThanOrEqual", ">=" => "GreaterThanOrEqual",
        _ => throw new ArgumentOutOfRangeException(nameof(op))
    };

    private EnumDecl ParseEnum()
    {
        var name = Eat(TokKind.Id).Text;
        Expect("{");
        var members = new List<EnumMember>();
        while (!Accept("}"))
        {
            if (Peek.Kind == TokKind.Eof) throw new ParseException("незакрытый enum", Peek.Line, Peek.Col);
            var id = Eat(TokKind.Id).Text;
            Expr? val = null;
            if (Accept("=")) val = ParseExpr();
            Accept(",");
            members.Add(new EnumMember(id, val));
        }
        return new EnumDecl(name, members);
    }

    private string ParseTypeName(int nesting = 0)
    {
        string typeName = Eat(TokKind.Id).Text;
        while (Accept("."))
            typeName += "." + Eat(TokKind.Id).Text;
        if (Accept("<"))
        {
            var arguments = new List<string>();
            do
            {
                arguments.Add(ParseTypeName(nesting + 1));
            }
            while (Accept(","));
            // Adjacent generic closers are a single shift token outside type positions.
            if (nesting > 0 && Check(">>"))
                _secondGenericClose = _i;
            else
                Expect(">");

            int expectedArity = typeName switch
            {
                "List" or "ObservableCollection" or "CollectionChange" or "Queue" or "Stack" => 1,
                "Dictionary" or "KeyValuePair" => 2,
                "Action" => arguments.Count is >= 1 and <= 16 ? arguments.Count : -1,
                "Func" => arguments.Count is >= 1 and <= 17 ? arguments.Count : -1,
                _ => arguments.Count // User class arity depends on imports and is checked after parsing.
            };
            if (expectedArity < 0)
                throw new ParseException(
                    typeName switch
                    {
                        "Action" => "Action ожидает от 1 до 16 параметров типа",
                        "Func" => "Func ожидает от 1 до 17 параметров типа",
                        _ => $"тип {typeName} не поддерживает указанное количество параметров типа"
                    }, Peek.Line, Peek.Col);
            if (arguments.Count != expectedArity)
                throw new ParseException($"{typeName} ожидает {expectedArity} параметр(а) типа, получено {arguments.Count}", Peek.Line, Peek.Col);

            typeName += "<" + string.Join(",", arguments) + ">";
        }

        while (Accept("["))
        {
            Expect("]");
            typeName += "[]";
        }

        return typeName;
    }

    private List<ParamDecl> ParseParams(bool allowReceiver = false)
    {
        var list = new List<ParamDecl>();
        if (Check(")")) return list;
        do
        {
            if (CheckId("this") && (!allowReceiver || list.Count != 0))
                throw new ParseException("this допустим только у первого параметра static-метода необобщённого класса", Peek.Line, Peek.Col);
            bool receiver = AcceptId("this");
            string type = ParseTypeName();
            string name = Eat(TokKind.Id).Text;
            list.Add(new ParamDecl(type, name) { IsReceiver = receiver });
        }
        while (Accept(","));
        return list;
    }

    private List<Stmt> ParseBlock()
    {
        var list = new List<Stmt>();
        while (!Check("}"))
        {
            if (Peek.Kind == TokKind.Eof) throw new ParseException("незакрытый блок", Peek.Line, Peek.Col);
            list.Add(ParseStmt());
        }
        Expect("}");
        return list;
    }

    private static readonly HashSet<string> TypeNames = new(StringComparer.Ordinal)
    {
        // common types
        "int", "float", "bool", "void", "string", "var",
        // extended types
        "List", "ObservableCollection", "CollectionChange", "Queue", "Stack", "Dictionary", "KeyValuePair", "Action", "Func",
        // warctaft 3 types
        "ability", "abilitybooleanfield", "abilitybooleanlevelarrayfield", "abilitybooleanlevelfield", "abilityintegerfield",
        "abilityintegerlevelarrayfield", "abilityintegerlevelfield", "abilityrealfield", "abilityreallevelarrayfield",
        "abilityreallevelfield", "abilitystringfield", "abilitystringlevelarrayfield", "abilitystringlevelfield", "agent",
        "aidifficulty", "alliancetype", "animtype", "armortype", "attacktype", "boolexpr", "buff", "button", "camerafield",
        "camerasetup", "code", "commandbuttoneffect", "conditionfunc", "damagetype", "defeatcondition", "defensetype",
        "destructable", "dialog", "dialogevent", "effect", "effecttype", "event", "eventid", "fgamestate", "filterfunc",
        "fogmodifier", "fogstate", "fogstyle", "force", "frameeventtype", "framehandle", "framepointtype", "gamecache",
        "gamedifficulty", "gameevent", "gamespeed", "gamestate", "gametype", "group", "handle", "hashtable", "heroattribute",
        "igamestate", "image", "integer", "item", "itembooleanfield", "itemintegerfield", "itempool", "itemrealfield",
        "itemstringfield", "itemTag", "itemtype", "leaderboard", "lightning", "limitop", "loadoutslot", "location",
        "mapcontrol", "mapdensity", "mapflag", "mapsetting", "mapvisibility", "metakeytype", "minimapicon", "mousebuttontype",
        "movetype", "multiboard", "multiboarditem", "nothing", "originframetype", "oskeytype", "pathingflag", "pathingtype",
        "placement", "player", "playercolor", "equipmentType", "playergameresult", "playerevent", "playerscore", "playerslotstate", "playerstate",
        "playerunitevent", "quest", "questitem", "race", "racepreference", "raritycontrol", "real", "rect", "regentype", "region",
        "sound", "soundtype", "startlocprio", "string", "subanimtype", "targetflag", "terraindeformation", "texmapflags",
        "textaligntype", "texttag", "timerdialog", "timer", "trackable", "trigger", "triggeraction", "triggercondition",
        "ubersplat", "unit", "unitbooleanfield", "unitcategory", "unitevent", "unitintegerfield", "unitpool", "unitrealfield",
        "unitstate", "unitstringfield", "unittype", "unitweaponbooleanfield", "unitweaponintegerfield", "unitweaponrealfield",
        "unitweaponstringfield", "version", "volumegroup", "weapontype", "weathereffect", "widget", "widgetevent",
    };

    private bool LooksLikeDecl()
    {
        if (Peek.Kind != TokKind.Id || _i + 1 >= tokens.Count) return false;

        int nameIndex = _i + 1;
        bool isQualifiedType = false;
        while (nameIndex + 1 < tokens.Count &&
               tokens[nameIndex].Kind == TokKind.Sym && tokens[nameIndex].Text == "." &&
               tokens[nameIndex + 1].Kind == TokKind.Id)
        {
            isQualifiedType = true;
            nameIndex += 2;
        }

        if (nameIndex < tokens.Count && tokens[nameIndex].Text == "<")
        {
            int depth = 0;
            do
            {
                if (tokens[nameIndex].Text == "<") depth++;
                else if (tokens[nameIndex].Text == ">") depth--;
                else if (tokens[nameIndex].Text == ">>") depth -= 2;
                nameIndex++;
                if (nameIndex >= tokens.Count && depth > 0)
                    return false;
            }
            while (depth > 0);
        }

        while (nameIndex + 1 < tokens.Count &&
               tokens[nameIndex].Kind == TokKind.Sym && tokens[nameIndex].Text == "[" &&
               tokens[nameIndex + 1].Kind == TokKind.Sym && tokens[nameIndex + 1].Text == "]")
        {
            nameIndex += 2;
        }

        if (nameIndex >= tokens.Count || tokens[nameIndex].Kind != TokKind.Id)
            return false;

        if (nameIndex + 1 < tokens.Count &&
            tokens[nameIndex + 1].Kind == TokKind.Sym && tokens[nameIndex + 1].Text == "(")
            return false;

        return isQualifiedType || TypeNames.Contains(Peek.Text) || _classTypeParameters?.Contains(Peek.Text) == true ||
               char.IsUpper(Peek.Text[0]);
    }

    private Stmt ParseStmt()
    {
        if (CheckId("if"))
        {
            Eat(TokKind.Id);
            Expect("(");
            var c = ParseExpr();
            Expect(")");
            List<Stmt> then = Accept("{") ? ParseBlock() : [ParseStmt()];
            List<Stmt>? els = null;
            if (AcceptId("else")) els = Accept("{") ? ParseBlock() : [ParseStmt()];
            return new IfStmt(c, then, els);
        }
        if (CheckId("do"))
        {
            var token = Eat(TokKind.Id);
            Expect("{");
            var body = ParseBlock();
            EatId("while");
            Expect("(");
            var condition = ParseExpr();
            Expect(")");
            Accept(";");
            return new DoWhileStmt(body, condition, token.Line, token.Col);
        }
        if (CheckId("while"))
        {
            Eat(TokKind.Id);
            Expect("(");
            var c = ParseExpr();
            Expect(")");
            Expect("{");
            return new WhileStmt(c, ParseBlock());
        }
        if (CheckId("foreach"))
        {
            var foreachToken = Eat(TokKind.Id);
            Expect("(");
            string itemType = ParseTypeName();
            string itemName = Eat(TokKind.Id).Text;
            EatId("in");
            var collection = ParseExpr();
            Expect(")");
            Expect("{");
            return new ForeachStmt(itemType, itemName, collection, ParseBlock(), foreachToken.Line, foreachToken.Col);
        }
        if (CheckId("for"))
        {
            Eat(TokKind.Id);
            Expect("(");
            Stmt? init = null;
            if (!Check(";")) init = ParseStmt();
            else Eat(TokKind.Sym);
            Expr? cond = null;
            if (!Check(";")) cond = ParseExpr();
            Expect(";");
            Stmt? step = null;
            if (!Check(")")) step = ParseStmt();
            Expect(")");
            Expect("{");
            return new ForStmt(init, cond, step, ParseBlock());
        }
        if (CheckId("break"))
        {
            var breakToken = Eat(TokKind.Id);
            Accept(";");
            return new BreakStmt(breakToken.Line, breakToken.Col);
        }
        if (CheckId("continue"))
        {
            var continueToken = Eat(TokKind.Id);
            Accept(";");
            return new ContinueStmt(continueToken.Line, continueToken.Col);
        }
        if (CheckId("return"))
        {
            Eat(TokKind.Id);
            if (Accept(";")) return new ReturnStmt(null);
            var e = ParseExpr();
            Accept(";");
            return new ReturnStmt(e);
        }
        bool constexpr = AcceptId("constexpr");
        if (constexpr || LooksLikeDecl())
        {
            var typeTok = Peek;
            string typeName = ParseTypeName();
            var id = Eat(TokKind.Id).Text;
            Expr? init = null;
            if (Accept("="))
            {
                if (Check("{") && (typeName.EndsWith("[]", StringComparison.Ordinal) ||
                    GenericTypes.Definition(typeName) is "List" or "ObservableCollection" or "Queue" or "Stack" or "Dictionary"))
                    init = ParseInitializer(new NewExpr(typeName, [], Peek.Line, Peek.Col));
                else init = ParseExpr();
            }
            else if (constexpr) throw new ParseException("constexpr требует инициализатор", typeTok.Line, typeTok.Col);
            Accept(";");
            return new VarStmt(typeName, id, init, typeTok.Line, typeTok.Col) { IsConstexpr = constexpr };
        }
        var expr = ParseExpr();
        if (expr is CallExpr
            {
                Callee: MemberExpr { Object: NameExpr { Name: "Lua" }, Name: "Raw" }
            } rawCall)
        {
            if (rawCall.Args.Count != 1)
                throw new ParseException("Lua.Raw ожидает ровно один аргумент", rawCall.Line, rawCall.Col);
            if (rawCall.Args[0] is not StrExpr rawCode)
                throw new ParseException("Lua.Raw ожидает строковый или многострочный raw-литерал", rawCall.Line, rawCall.Col);
            Accept(";");
            return new RawLuaStmt(rawCode.Text, rawCall.Line, rawCall.Col);
        }
        if (Accept("="))
        {
            var v = Check("{") ? ParseInitializer(new NewExpr("", [], Peek.Line, Peek.Col) { RequiresCollection = true }) : ParseExpr();
            Accept(";");
            return new AssignStmt(expr, v);
        }
        if (Accept("+="))
        {
            var v = ParseExpr();
            Accept(";");
            return new AssignStmt(expr, new BinaryExpr("+", expr, v)) { IsAddOrRemove = true };
        }
        if (Accept("-="))
        {
            var v = ParseExpr();
            Accept(";");
            return new AssignStmt(expr, new BinaryExpr("-", expr, v)) { IsAddOrRemove = true };
        }
        if (Accept("*="))
        {
            var v = ParseExpr();
            Accept(";");
            return new AssignStmt(expr, new BinaryExpr("*", expr, v));
        }
        if (Accept("/="))
        {
            var v = ParseExpr();
            Accept(";");
            return new AssignStmt(expr, new BinaryExpr("/", expr, v));
        }
        if (Accept("%="))
        {
            var v = ParseExpr();
            Accept(";");
            return new AssignStmt(expr, new BinaryExpr("%", expr, v));
        }
        foreach (var (assignmentOperator, binaryOperator) in new[]
        {
            ("<<=", "<<"),
            (">>=", ">>"),
            ("|=", "|"),
            ("&=", "&"),
            ("^=", "^")
        })
        {
            if (!Accept(assignmentOperator))
                continue;

            var value = ParseExpr();
            Accept(";");
            return new AssignStmt(expr, new BinaryExpr(binaryOperator, expr, value));
        }
        if (Check("++") || Check("--"))
        {
            var op = Eat(TokKind.Sym);
            Accept(";");
            return new AssignStmt(expr, new BinaryExpr(op.Text == "++" ? "+" : "-", expr,
                new NumExpr("1", op.Line, op.Col), op.Line, op.Col));
        }
        Accept(";");
        return new ExprStmt(expr);
    }

    // Full remaining methods (ParseExpr through Eat) are identical to the version in /tmp/Parser.cs
    public Expr ParseExpressionOnly()
    {
        var expression = ParseExpr();
        if (Peek.Kind != TokKind.Eof)
            throw new ParseException($"лишний токен в выражении: {Peek.Text}", Peek.Line, Peek.Col);
        return expression;
    }

    private Expr ParseExpr() => TryParseLambda() ?? ParseOr();

    private InterpolatedExpr ParseInterpolatedString(Token token)
    {
        var parts = new List<InterpolatedPart>();
        var literal = new System.Text.StringBuilder();
        string text = token.Text;

        void FlushLiteral()
        {
            if (literal.Length == 0) return;
            parts.Add(InterpolatedPart.Literal(literal.ToString()));
            literal.Clear();
        }

        for (int i = 0; i < text.Length;)
        {
            if (text[i] == '{' && i + 1 < text.Length && text[i + 1] == '{')
            {
                literal.Append('{');
                i += 2;
                continue;
            }

            if (text[i] == '}' && i + 1 < text.Length && text[i + 1] == '}')
            {
                literal.Append('}');
                i += 2;
                continue;
            }

            if (text[i] == '}')
                throw new ParseException("одиночная закрывающая фигурная скобка в интерполируемой строке", token.Line, token.Col);

            if (text[i] != '{')
            {
                literal.Append(text[i++]);
                continue;
            }

            FlushLiteral();
            int expressionStart = ++i;
            int depth = 1;
            char quote = '\0';
            bool escaped = false;

            while (i < text.Length && depth > 0)
            {
                char current = text[i];
                if (quote != '\0')
                {
                    if (escaped) escaped = false;
                    else if (current == '\\') escaped = true;
                    else if (current == quote) quote = '\0';
                    i++;
                    continue;
                }

                if (current is '"' or '\'')
                {
                    quote = current;
                    i++;
                    continue;
                }

                if (current == '{') depth++;
                else if (current == '}') depth--;
                i++;
            }

            if (depth != 0)
                throw new ParseException("незакрытое выражение интерполяции", token.Line, token.Col);

            string expressionText = text[expressionStart..(i - 1)].Trim();
            if (expressionText.Length == 0)
                throw new ParseException("пустое выражение интерполяции", token.Line, token.Col);

            var expression = new Parser(new Lexer(expressionText).Lex()).ParseExpressionOnly();
            parts.Add(InterpolatedPart.Value(expression));
        }

        FlushLiteral();
        return new InterpolatedExpr(parts, token.Line, token.Col);
    }
    private Expr ParseOr()
    {
        var left = ParseAnd();
        while (Check("||"))
        {
            var op = Eat(TokKind.Sym);
            left = new BinaryExpr(op.Text, left, ParseAnd(), op.Line, op.Col);
        }
        return left;
    }

    private Expr ParseAnd()
    {
        var left = ParseBitOr();
        while (Check("&&"))
        {
            var op = Eat(TokKind.Sym);
            left = new BinaryExpr(op.Text, left, ParseBitOr(), op.Line, op.Col);
        }
        return left;
    }

    private Expr ParseBitOr()
    {
        var left = ParseBitXor();
        while (Check("|"))
        {
            var op = Eat(TokKind.Sym);
            left = new BinaryExpr(op.Text, left, ParseBitXor(), op.Line, op.Col);
        }
        return left;
    }

    private Expr ParseBitXor()
    {
        var left = ParseBitAnd();
        while (Check("^"))
        {
            var op = Eat(TokKind.Sym);
            left = new BinaryExpr(op.Text, left, ParseBitAnd(), op.Line, op.Col);
        }
        return left;
    }

    private Expr ParseBitAnd()
    {
        var left = ParseEq();
        while (Check("&"))
        {
            var op = Eat(TokKind.Sym);
            left = new BinaryExpr(op.Text, left, ParseEq(), op.Line, op.Col);
        }
        return left;
    }

    private Expr ParseEq()
    {
        var left = ParseRel();
        while (Check("==") || Check("!="))
        {
            var op = Eat(TokKind.Sym);
            left = new BinaryExpr(op.Text, left, ParseRel(), op.Line, op.Col);
        }
        return left;
    }

    private Expr ParseRel()
    {
        var left = ParseShift();
        while (Check("<") || Check(">") || Check("<=") || Check(">="))
        {
            var op = Eat(TokKind.Sym);
            left = new BinaryExpr(op.Text, left, ParseShift(), op.Line, op.Col);
        }
        return left;
    }

    private Expr ParseShift()
    {
        var left = ParseAdd();
        while (Check("<<") || Check(">>"))
        {
            var op = Eat(TokKind.Sym);
            left = new BinaryExpr(op.Text, left, ParseAdd(), op.Line, op.Col);
        }
        return left;
    }

    private Expr ParseAdd()
    {
        var left = ParseMul();
        while (Check("+") || Check("-"))
        {
            var op = Eat(TokKind.Sym);
            left = new BinaryExpr(op.Text, left, ParseMul(), op.Line, op.Col);
        }
        return left;
    }

    private Expr ParseMul()
    {
        var left = ParseUnary();
        while (Check("*") || Check("/") || Check("%"))
        {
            var op = Eat(TokKind.Sym);
            left = new BinaryExpr(op.Text, left, ParseUnary(), op.Line, op.Col);
        }
        return left;
    }

    private Expr ParseUnary()
    {
        if (Check("!") || Check("-"))
        {
            var op = Eat(TokKind.Sym);
            return new UnaryExpr(op.Text, ParseUnary(), op.Line, op.Col);
        }

        return ParsePost();
    }
    private Expr ParsePost() 
    { 
        var e = ParsePrimary(); 
        while (true) 
        { 
            if (Accept(".")) 
            { 
                var id = Eat(TokKind.Id); 
                e = new MemberExpr(e, id.Text, id.Line, id.Col); 
            }
            else if (Accept("["))
            {
                Expr idx;
                if (Accept("^"))
                    idx = new FromEndExpr(ParseExpr(), Peek.Line, Peek.Col);
                else
                    idx = ParseExpr();
                Expect("]");
                e = new IndexExpr(e, idx, e.Line, e.Col);
            }
            else if (Accept("(")) 
            { 
                var line = e.Line; 
                var col = e.Col; 
                e = new CallExpr(e, ParseArguments(), line, col);
            } 
            else 
                break; 
        } 
        return e; 
    }
    private List<Expr> ParseArguments()
    {
        var args = new List<Expr>();
        if (!Check(")"))
        {
            do args.Add(ParseExpr());
            while (Accept(","));
        }
        Expect(")");
        return args;
    }

    private LambdaExpr? TryParseLambda()
    {
        var start = Peek;
        List<ParamDecl> parameters;
        if (start.Kind == TokKind.Id && tokens[_i + 1] is { Kind: TokKind.Sym, Text: "=>" })
        {
            parameters = [new ParamDecl("", start.Text)];
            _i += 2;
        }
        else if (Check("("))
        {
            // Parameter types cannot contain parentheses. Leave grouped expressions untouched.
            int close = _i + 1;
            while (tokens[close].Kind != TokKind.Eof && tokens[close].Text is not ("(" or ")" or ";" or "{"))
                close++;
            if (tokens[close].Text != ")" || tokens[close + 1] is not { Kind: TokKind.Sym, Text: "=>" })
                return null;

            _i++;
            if (Peek.Kind == TokKind.Id && tokens[_i + 1].Text is "," or ")")
            {
                parameters = [];
                do { parameters.Add(new ParamDecl("", Eat(TokKind.Id).Text)); }
                while (Accept(","));
            }
            else
                parameters = ParseParams();
            Expect(")");
            Expect("=>");
        }
        else
            return null;

        if (Accept("{"))
            return new LambdaExpr(parameters, ParseBlock(), start.Line, start.Col);
        return new LambdaExpr(parameters, [], start.Line, start.Col) { ExpressionBody = ParseExpr() };
    }

    private Expr ParsePrimary()
    {
        if (Check("["))
            return ParseInitializer(new NewExpr("", [], Peek.Line, Peek.Col) { RequiresCollection = true });
        if (Accept("("))
        {
            var grouped = ParseExpr();
            Expect(")");
            return grouped;
        }
        if (Peek.Kind == TokKind.Interpolated)
        {
            var interpolated = tokens[_i++];
            return ParseInterpolatedString(interpolated);
        }
        if (CheckId("nameof"))
        {
            var nameOfToken = Eat(TokKind.Id);
            Expect("(");
            var target = ParseExpr();
            Expect(")");
            return new NameOfExpr(target, nameOfToken.Line, nameOfToken.Col);
        }
        if (CheckId("new")) 
        { 
            var newTok = Eat(TokKind.Id);
            string type = Check("(") ? "" : ParseTypeName();
            List<Expr> args = [];
            if (Accept("(")) args = ParseArguments();
            else if (!Check("{") && !type.EndsWith("[]", StringComparison.Ordinal))
                throw new ParseException("ожидалось «(» или «{»", Peek.Line, Peek.Col);
            var creation = new NewExpr(type, args, newTok.Line, newTok.Col);
            return Check("{") ? ParseInitializer(creation) : creation;
        }
        if (CheckId("this")) { var t = Eat(TokKind.Id); return new ThisExpr(t.Line, t.Col); }
        if (CheckId("true")) { var t = Eat(TokKind.Id); return new BoolExpr(true, t.Line, t.Col); }
        if (CheckId("false")) { var t = Eat(TokKind.Id); return new BoolExpr(false, t.Line, t.Col); }
        if (CheckId("null")) { var t = Eat(TokKind.Id); return new NullExpr(t.Line, t.Col); }
        var tok = tokens[_i++]; return tok.Kind switch { TokKind.Id => new NameExpr(tok.Text, tok.Line, tok.Col), TokKind.Num => new NumExpr(tok.Text, tok.Line, tok.Col), TokKind.Str => new StrExpr(tok.Text, tok.Line, tok.Col), TokKind.Raw => new RawExpr(tok.Text, tok.Line, tok.Col), _ => throw new ParseException($"неожиданный токен {tok.Text}", tok.Line, tok.Col), };
    }

    // A leading '[' denotes a nested collection unless its matching ']' is
    // followed by '='. Quoted brackets are single literal tokens.
    private bool IsKeyedEntry()
    {
        if (!Check("[")) return false;
        int depth = 0;
        for (int i = _i; i + 1 < tokens.Count; i++)
        {
            if (tokens[i].Kind != TokKind.Sym) continue;
            if (tokens[i].Text == "[") depth++;
            if (tokens[i].Text == "]" && --depth == 0)
                return tokens[i + 1] is { Kind: TokKind.Sym, Text: "=" };
        }
        return false;
    }

    private NewExpr ParseInitializer(NewExpr creation)
    {
        string close = Accept("[") ? "]" : "}";
        if (close == "}") Expect("{");
        var members = new List<MemberInitializer>();
        var elements = new List<ElementInitializer>();
        while (!Check(close))
        {
            bool member = Peek.Kind == TokKind.Id && tokens[_i + 1] is { Kind: TokKind.Sym, Text: "=" };
            if (member ? creation.RequiresCollection || elements.Count != 0 : members.Count != 0)
                throw new ParseException("нельзя смешивать свойства и элементы коллекции", Peek.Line, Peek.Col);
            if (member)
            {
                var name = Eat(TokKind.Id);
                Expect("=");
                members.Add(new MemberInitializer(name.Text, ParseExpr(), name.Line, name.Col));
            }
            else if (IsKeyedEntry())
            {
                Expect("[");
                var key = ParseExpr();
                Expect("]");
                Expect("=");
                elements.Add(new ElementInitializer(ParseExpr(), key, IsIndexer: true));
            }
            else if (Accept("{"))
            {
                var key = ParseExpr();
                Expect(",");
                elements.Add(new ElementInitializer(ParseExpr(), key));
                Expect("}");
            }
            else elements.Add(new ElementInitializer(ParseExpr()));
            if (!Accept(",")) break;
        }
        Expect(close);
        return creation with { Initializers = members, Elements = elements };
    }

    private void SkipVis() { while (CheckId("public") || CheckId("private")) Eat(TokKind.Id); }
    private bool CheckId(string id) => Peek.Kind == TokKind.Id && Peek.Text == id;
    private bool Check(string sym) => Peek.Kind == TokKind.Sym && Peek.Text == sym;
    private bool Accept(string sym) { if (!Check(sym)) return false; _i++; return true; }
    private void Expect(string sym) { if (!Accept(sym)) throw new ParseException($"ожидалось «{sym}», получено {Peek.Text}", Peek.Line, Peek.Col); }
    private void EatId(string id) { if (!CheckId(id)) throw new ParseException($"ожидалось {id}", Peek.Line, Peek.Col); _i++; }
    private Token Eat(TokKind k) { var t = tokens[_i++]; if (t.Kind != k) throw new ParseException($"ожидалось {k}, получено {t.Text}", t.Line, t.Col); return t; }
}