const test = require("node:test");
const assert = require("node:assert/strict");
const { indexSource, hierarchy } = require("../out/symbolIndex");

test("nested declarations retain UTF-16 name ranges, signatures and variables", () => {
    const text = `// 🧭
namespace Game.Units {
    using Core;
    const int Id = 'hfoo';
    delegate void OnHit(int damage);
    enum Mode { Idle, Move = 2, Cast }
    [Inline] public int Twice(int n) => n * 2;
    interface IHit { void Hit(int damage); }
    public class Страж : Core.Unit, IHit {
        private Dictionary<int, List<string>> Names;
        public Страж(int hp) { int bonus = 2; }
        ~Страж() { }
        public static void Tick(float dt) {
            var temp = new Core.Unit();
            foreach (var entry in Names) { string[][] rows = new string[][]; }
            for (int i = 0; i < 3; i++) { Print(i); }
        }
    }
}`.replaceAll("\n", "\r\n");
    const { root, imports, lines } = indexSource("a", text);
    assert.equal(lines[1], text.indexOf("namespace"));
    assert.equal(root.name, "Game.Units");
    assert.deepEqual(imports, ["Core"]);
    assert.deepEqual(root.children.map(c => c.kind), ["constant", "delegate", "enum", "function", "interface", "class"]);
    assert.deepEqual(root.children[2].children.map(c => c.name), ["Idle", "Move", "Cast"]);
    const cls = root.children[5];
    assert.deepEqual(cls.bases, ["Core.Unit", "IHit"]);
    assert.deepEqual(cls.children.map(c => c.name), ["Names", "Страж", "~Страж", "Tick"]);
    assert.equal(cls.children[0].detail, "private Dictionary<int,List<string>>");
    assert.equal(cls.children[1].kind, "constructor");
    assert.deepEqual(cls.children[3].children.map(c => [c.name, c.detail]),
        [["dt","float"],["temp","Core.Unit"],["entry","var"],["rows","string[][]"],["i","int"]]);
    function check(node) {
        assert.equal(text.slice(node.nameStart, node.nameEnd), node.name);
        for (const child of node.children) {
            assert.ok(node.start <= child.start && child.end <= node.end);
            check(child);
        }
    }
    check(root);
});

test("comments, raw strings, hooks and unfinished blocks", () => {
    const text = `namespace N {
        /* class Fake {} */ string s = """} " class Fake {}""";
        hook void Cast() {
            // int hidden;
            Print($"class Bogus {x}");
            int realValue = 3;`;
    const { root } = indexSource("a", text);
    assert.deepEqual(root.children.map(c => c.name), ["s", "Cast"]);
    assert.deepEqual(root.children[1].children.map(c => c.name), ["realValue"]);
    assert.equal(root.children[1].end, text.length);
    assert.equal(indexSource("b", "// namespace Fake {}"), undefined);
});

test("resolve direct supertypes and implementations across namespaces without guessing", () => {
    const files = [
        "namespace A { interface I {} interface J : I {} class Base : J {} }",
        "namespace B { class Base {} }",
        "namespace C { using A; using B; class Bad : Base {} class Good : A.Base, J {} }",
        "namespace D { using B; class Base {} class Local : Base {} }"
    ].map((s,i) => indexSource(String(i), s));
    const types = hierarchy(files);
    const get = name => types.find(t => t.node.name === name);
    assert.deepEqual(get("Bad").parents, []);
    assert.deepEqual(get("Good").parents.map(t => t.node.name), ["Base", "J"]);
    assert.deepEqual(get("J").children.map(t => t.node.name), ["Base", "Good"]);
    assert.equal(get("Local").parents[0].source.uri, "3");
    assert.equal(get("I").children[0].node.name, "J");
});

test("manifest provides an Explorer view with refresh and focus commands", () => {
    const { contributes } = require("../package.json");
    assert.ok(contributes.views.explorer.some(view => view.id === "jasssharp.symbols"));
    assert.ok(contributes.commands.some(c => c.command === "jasssharp.showSymbols"));
    assert.ok(contributes.menus["view/title"].some(c => c.command === "jasssharp.refreshSymbols"));
});

test("event members keep their delegate types and coexist with native event handles", () => {
    const source = indexSource("test", `namespace UI { class C {
        private event handle;
        event Handle() => handle;
        public event Action<CollectionChange<int>> Items;
        public event HitHandler Hit;
    } }`);
    const members = source.root.children[0].children;
    assert.deepEqual(members.map(d => [d.kind, d.name]), [
        ["field", "handle"], ["method", "Handle"], ["event", "Items"], ["event", "Hit"]
    ]);
    assert.equal(members[2].detail, "public Action<CollectionChange<int>>");
});

test("interfaces distinguish event contracts from methods returning native event handles", () => {
    const source = indexSource("test", `namespace UI { interface IView {
        event Action<string> PropertyChanged;
        event Handle();
    } }`);
    const members = source.root.children[0].children;
    assert.deepEqual(members.map(d => [d.kind, d.name]), [
        ["event", "PropertyChanged"], ["method", "Handle"]
    ]);
    assert.equal(members[0].detail, "Action<string>");
});

test("properties keep complete ranges without leaking accessor locals into the class", () => {
    const text = `namespace Model {
        interface IRead { int Value { get; } }
        class Sensor : IRead {
            public string Name { get; private set; }
            int Value { get { int temp = 1; return temp; } }
            bool Ready => Value > 0;
            List<int> Samples { get; set; }
            void Reset() {}
        }
    }`;
    const [contract, sensor] = indexSource("test", text).root.children;
    assert.equal(contract.children[0].kind, "property");
    assert.deepEqual(sensor.children.map(d => [d.kind, d.name]), [
        ["property", "Name"], ["property", "Value"], ["property", "Ready"],
        ["property", "Samples"], ["method", "Reset"]
    ]);
    assert.equal(sensor.children[1].children[0].name, "temp");
    const ready = sensor.children[2];
    assert.equal(text.slice(ready.start, ready.end), "bool Ready => Value > 0;");
    assert.equal(sensor.children[3].detail, "List<int>");
});

test("signature help follows constructor chains and includes inherited overloads once", () => {
    const { localSignatures } = require("../out/symbolIndex");
    const text = `namespace N {
        class A {
            A(int n) {}
            int Add(int n) => n;
            float Add(float n) => n;
            private void Add(bool n) {}
        }
        class B : A {
            B() : this(2) {}
            B(int n) : base((n + 1)) { int tmp = n; }
            int Add(int x) => x + 1;
            static int Add(int a, int b) => a + b;
        }
    }`;
    const source = indexSource("a", text);
    const b = source.root.children[1];
    assert.deepEqual(b.children.map(m => m.kind), ["constructor", "constructor", "method", "method"]);
    assert.deepEqual(b.children[1].children.map(p => p.name), ["n", "tmp"]);
    const labels = (...args) => localSignatures(source, ...args).map(s =>
        s.owner.name + "(" + s.parameters.map(p => p.detail).join(",") + ")");
    assert.deepEqual(labels(text.indexOf("base("), "base"), ["A(int)"]);
    assert.deepEqual(labels(text.indexOf("this("), "this"), ["B(int)"]);
    assert.deepEqual(labels(0, "B", "B", "new"), ["B()", "B(int)"]);
    assert.deepEqual(labels(0, "Add", "B", "instance"), ["B(int)", "A(float)"]);
    assert.deepEqual(labels(0, "Add", "B", "static"), ["B(int,int)"]);
});

test("extension help hides the receiver and respects imports in the generated library catalog", () => {
    const { visibleExtensions, extensionSignatures } = require("../out/symbolIndex");
    const builtins = require("../out/extensionMethods.json");
    const source = indexSource("a", `namespace Demo {
        using BitFlags;
        class Tools { static int Times(this int value, int n) => value * n; }
    }`);
    const local = extensionSignatures([source]);
    assert.deepEqual(local[0].parameters, ["int n"]);
    assert.equal(local[0].receiver, "int");
    const methods = visibleExtensions(source, "int", [...builtins, ...local]);
    assert.deepEqual(methods.find(m => m.name === "WithoutFlags").parameters, ["int mask"]);
    assert.equal(methods.some(m => m.name === "Times"), true);
    assert.equal(methods.some(m => m.name === "DegToRad"), false);
    assert.equal(visibleExtensions(source, "float", builtins).length, 0);
    const math = indexSource("b", "namespace App { using Math; }");
    const angle = visibleExtensions(math, "float", builtins).find(m => m.name === "DegToRad");
    assert.deepEqual(angle.parameters, []);
    assert.equal(angle.ret, "float");
});

test("extension chains preserve nested arguments and numeric receivers", () => {
    const { extensionChain, tokenize } = require("../out/symbolIndex");
    assert.deepEqual(extensionChain("return degrees.Clamp(0.0, Max(360.0, cap)).Deg"),
        {receiver: "degrees", methods: ["Clamp"]});
    assert.deepEqual(extensionChain("obj.flags.WithFlags(1).WithoutFlags(2)."),
        {receiver: "obj.flags", methods: ["WithFlags", "WithoutFlags"]});
    assert.deepEqual(extensionChain("180.0.DegToRad()."), {receiver: "180.0", methods: ["DegToRad"]});
    assert.deepEqual(tokenize("3.Exp() + 1e-2").map(t => t.text), ["3", ".", "Exp", "(", ")", "+", "1e-2"]);
    assert.equal(extensionChain("return value."), undefined);
});

test("using completion merges project and generated library modules, excluding self and imports", () => {
    const { usingContext, moduleCatalog, moduleCompletions } = require("../out/symbolIndex");
    const library = require("../out/modules.json");
    const project = moduleCatalog([
        indexSource("game", "namespace Game.Main { }"),
        indexSource("stats", "namespace Game.Stats { class Hero {} }"),
        indexSource("stats2", "namespace Game.Stats { class Level {} }"),
    ]);
    const source = "namespace Game.Main { using Math; using ";
    const context = usingContext(source, source.length);
    const items = moduleCompletions(context, project, library);
    const names = items.map(i => i.name);
    assert.deepEqual(names.slice(0, 1), ["Game.Stats"]);
    assert.deepEqual(items[0].symbols, ["Hero", "Level"]);
    assert.equal(items[0].project, true);
    assert.equal(names.includes("Game.Main") || names.includes("Math"), false);
    assert.ok(names.includes("Warcraft3") && names.includes("Warcraft3.Units"));
    assert.ok(names.includes("TileGrid") && names.includes("BitFlags"));
    assert.ok(items.find(i => i.name === "TileGrid").symbols.includes("TileCoord"));
    assert.equal(names.length, new Set(names).size);
    assert.equal(context.semicolon, ";");
});

test("using completion replaces a dotted path only once, including a suffix after the caret", () => {
    const { usingContext, moduleCompletions } = require("../out/symbolIndex");
    const library = require("../out/modules.json");
    const source = "namespace Game { using Warcraft3.Units; using warcraft3.obsolete; }";
    const context = usingContext(source, source.indexOf("obsolete"));
    const items = moduleCompletions(context, [], library);
    assert.ok(items.every(i => i.name.startsWith("Warcraft3.") && i.name !== "Warcraft3.Units"));
    const name = items.find(i => i.name === "Warcraft3.ObjectData").name;
    assert.equal(source.slice(0, context.start) + name + context.semicolon + source.slice(context.end),
        "namespace Game { using Warcraft3.Units; using Warcraft3.ObjectData; }");
    const exact = "namespace Game { using Math;";
    assert.deepEqual(moduleCompletions(usingContext(exact, exact.length - 1), [], library)
        .map(m => m.name), ["Math"]);
});

test("using completion ignores comments, string literals, expressions and method bodies", () => {
    const { usingContext } = require("../out/symbolIndex");
    for (const tail of ["// using ", "/* using Math", 'string s = "using ', "Myusing ", "void F() { using ", "hero."]) {
        const source = "namespace Demo { " + tail;
        assert.equal(usingContext(source, source.length), undefined, tail);
    }
});

test("object initializer completion filters imported, inherited and nested members", () => {
    const { initializerContext, initializerMembers } = require("../out/symbolIndex");
    const model = indexSource("model", `namespace Game.Model {
        class Actor { public int Level { get; set; } }
        class Weapon { public int Damage; }
        class Hero : Actor {
            public int Id { get; }
            public int Power => Level;
            public int Max { get; private set; }
            private int hp;
            public static int Shared;
            public event Action Changed;
            public int Health { get => hp; set { hp = value; } }
            public Weapon MainHand;
        }
    }`);
    function complete(expression) {
        const text = "namespace Demo { using Game.Model; void F() { var x = " + expression;
        const source = indexSource("demo", text);
        const context = initializerContext(source, text.length);
        return context && initializerMembers(source, hierarchy([source, model]), context).map(m => m.name);
    }
    assert.deepEqual(complete("new Hero(Next(1, 2)) { "), ["Health", "MainHand", "Level"]);
    assert.deepEqual(complete("new Hero { Level = 3, MainHand = new Weapon() { Da"), ["Damage"]);
    assert.deepEqual(complete("new Game.Model.Hero() { MainHand = new Weapon { Damage = 3 }, Level = 2, "), ["Health"]);
    assert.equal(complete("new Hero { Health = Next(1, "), undefined);
    assert.equal(complete("new Hero { Health = "), undefined);
    assert.equal(complete("Foo() { "), undefined);
});

test("initializer completion permits private setters in their declaring class", () => {
    const { initializerContext, initializerMembers } = require("../out/symbolIndex");
    const text = "namespace Game { class Hero { public int Id { get; private set; } static Hero Create() => new Hero { ";
    const source = indexSource("hero", text + " }; } }");
    const context = initializerContext(source, text.length);
    assert.deepEqual(initializerMembers(source, hierarchy([source]), context).map(m => m.name), ["Id"]);
});

test("target-typed new uses the visible declaration, assignment or return type", () => {
    const { targetNewType, initializerContext, initializerMembers, localSignatures } = require("../out/symbolIndex");
    const model = "class Gear { public int Power { get; set; } public Gear(int level) {} }";
    for (const body of [
        "void F() { Gear item = new(1) { ",
        "void F(Gear item) { item = new(1) { ",
        "Gear F() { return new(1) { ",
        "Gear F() => new(1) { "
    ]) {
        const text = "namespace Demo { " + model + body;
        const src = indexSource("demo", text + " Power = 5 }; } }");
        const open = text.indexOf("new(") + 3;
        const type = targetNewType(src, open);
        assert.equal(type, "Gear", body);
        const signatures = localSignatures(src, open, "new", type, "new");
        assert.deepEqual(signatures[0].parameters.map(p => p.name), ["level"]);
        const init = initializerContext(src, text.length);
        assert.deepEqual(initializerMembers(src, hierarchy([src]), init).map(p => p.name), ["Power"]);
    }
});

test("collection initializers retain normal expression completion and var provides no target", () => {
    const { initializerContext, targetNewType } = require("../out/symbolIndex");
    for (const line of ["List<int> values = new() { ", "var values = new List<int> { ", "var item = new() { "]) {
        const text = "namespace Demo { void Run() { " + line;
        const src = indexSource("demo", text + " }; } }");
        assert.equal(initializerContext(src, text.length), undefined);
        if (line.startsWith("var item")) assert.equal(targetNewType(src, text.indexOf("new(") + 3), undefined);
    }
});
