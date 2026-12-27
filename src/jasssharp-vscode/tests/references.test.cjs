const test = require("node:test");
const assert = require("node:assert/strict");
const { indexSource, hierarchy } = require("../out/symbolIndex");
const { References } = require("../out/references");

function project(...texts) {
    const sources = texts.map((text, i) => indexSource(String(i), text));
    const refs = new References(sources, hierarchy(sources));
    const at = (file, text, offset = 0) => {
        const pos = texts[file].indexOf(text);
        assert.ok(pos >= 0, text);
        return refs.at(String(file), pos + offset);
    };
    return { refs, at };
}

test("namespace, inherited members, static and instance calls bind to declarations", () => {
    const { at } = project(
        "namespace Game.Core { class Base { int hp; void Heal() { this.hp++; } } void Reset() {} }",
        "namespace Player { using Game.Core; class Hero : Base { Hero() {} void Run() { this.Heal(); Heal(); Game.Core.Reset(); } } }",
        "namespace App { using Player; void Main() { var h = new Hero(); h.Run(); } }"
    );
    const run = at(1, "Run()");
    assert.equal(at(2, "Run()"), run);
    assert.equal(at(0, "Heal()").uses.length, 2);
    assert.equal(at(0, "hp;").uses.length, 1);
    assert.equal(at(0, "Reset()").uses[0].caller, run);
    assert.deepEqual(run.calls.map(site => site.target.node.name), ["Heal", "Heal", "Reset"]);
    assert.deepEqual(at(2, "Main()").calls.map(site => site.target.node.kind), ["constructor","method"]);
});

test("ambiguous names and unknown receivers do not fall back to unrelated declarations", () => {
    const { at } = project("namespace A { void Run() {} }", "namespace B { void Run() {} }",
        "namespace C { using A; using B; void Start() { Run(); A.Run(); B.Run(); x.Run(); } }");
    assert.equal(at(2, "Run();"), undefined);
    assert.equal(at(2, "x.Run", 2), undefined);
    assert.equal(at(0, "Run()").uses.length, 1);
    assert.equal(at(1, "Run()").uses.length, 1);
});

test("locals respect blocks and loop bounds while excluding comments, strings and member names", () => {
    const { at, refs } = project(`namespace Test { class C { int x;
        void Run(int p) {
            if (true) { int x = p; Print(x); }
            this.x = x + p; // x
            Print("p");
            for (int i = 0; i < p; i++) { Print(i); }
            Print(i);
        }
    } }`);
    const field = at(0, "x;");
    assert.equal(field.uses.length, 2);
    assert.equal(at(0, "x = p").uses.length, 1);
    assert.equal(at(0, "i = 0").uses.length, 3);
    const param = at(0, "p) {");
    assert.equal(param.uses.length, 3);
    assert.equal(refs.renameError(param, "amount"), undefined);
    for (const name of ["x","i","if","end","42","a.b"]) assert.ok(refs.renameError(param, name));
    assert.ok(refs.renameError(field, "damage"));
});

test("rename declines opaque references, lambda captures and shadowing", () => {
    for (const body of ['Print($"hp {x}");', 'Lua.Raw("print(x)");', 'if (true) { int x = 1; }',
        "Func<int, int> scale = y => y * x;", "Action cb = () => { Print(x); };"]) {
        const { refs, at } = project("namespace N { void F(int x) { " + body + " } }");
        assert.ok(refs.renameError(at(0,"x)"), "changed"), body);
    }
});

test("expression methods keep parameter renaming unless they contain another arrow", () => {
    const plain = project("namespace N { int Twice(int x) => x * 2; }");
    assert.equal(plain.refs.renameError(plain.at(0, "x)"), "amount"), undefined);
    const closure = project("namespace N { Func<int, int> Scale(int x) => y => y * x; }");
    assert.ok(closure.refs.renameError(closure.at(0, "x)"), "amount"));
});

test("foreach variable scope excludes the collection expression and the next statement", () => {
    const { at } = project("namespace N { int[] values; void F() { foreach (var values in values) { Print(values); } Print(values); } }");
    assert.equal(at(0, "values;").uses.length, 2);
    assert.equal(at(0, "values in").uses.length, 1);
});

test("property chains and nameof resolve to inherited properties", () => {
    const { at } = project(`namespace Model {
        class Base { int Value { get; set; } }
        class Sensor : Base { string Label => nameof(Value); }
        class Panel { Sensor Current { get; set; } void Reset() { this.Current.Value = 0; } }
    }`);
    const value = at(0, "Value {");
    assert.equal(value.node.kind, "property");
    assert.equal(at(0, "Value ="), value);
    assert.equal(at(0, "Value)"), value);
});

test("constexpr declarations keep their kind, scope and references", () => {
    const { at } = project(`namespace Rules {
        public constexpr int Rate = 32;
        constexpr int Ticks(int n) => n * Rate;
        int Read() { constexpr var duration = Ticks(3); return duration; }
    }`);
    const rate = at(0, "Rate =");
    assert.equal(rate.node.kind, "constant");
    assert.equal(at(0, "Rate;"), rate);
    const ticks = at(0, "Ticks(int");
    assert.equal(ticks.node.kind, "function");
    assert.equal(at(0, "Ticks(3)"), ticks);
    const duration = at(0, "duration =");
    assert.equal(duration.node.kind, "local");
    assert.equal(at(0, "duration;"), duration);
});

test("imported extensions navigate to a unique method and keep the receiver parameter", () => {
    const { at } = project(
        "namespace Tools { class Ext { public static int Scale(this int n, int factor) => n * factor; } }",
        "namespace Demo { using Tools; int Run(int x) => x.Scale(3); }",
        "namespace Other { int Run(int x) => x.Scale(3); }"
    );
    const decl = at(0, "Scale(");
    assert.equal(decl.node.extensionReceiver, "int");
    assert.deepEqual(decl.node.children.map(c => c.name), ["n", "factor"]);
    assert.equal(at(0, "n *"), at(0, "n, int"));
    assert.equal(at(1, "Scale("), decl);
    assert.equal(at(2, "Scale("), undefined);
});

test("readonly structs expose positional members, interfaces and constructor signatures", () => {
    const { localSignatures } = require("../out/symbolIndex");
    const text = "namespace Map { interface IPoint { int X { get; } } readonly struct Point(int X, int Y) : IPoint { int Sum() => X + Y; } readonly struct Flag(bool On); int Read() { var p = new Point(1,2); return p.X; } }";
    const source = indexSource("0", text);
    const point = source.root.children[1];
    assert.equal(point.kind, "struct");
    assert.deepEqual(point.bases, ["IPoint"]);
    assert.equal(source.root.children[2].children[0].name, "On");
    const signatures = localSignatures(source, text.indexOf("new Point"), "Point", "Point", "new");
    assert.deepEqual(signatures.map(s => s.parameters.map(p => p.name)), [["X", "Y"]]);
    const { at } = project(text);
    const x = at(0, "X, int Y");
    assert.equal(x.node.kind, "property");
    assert.equal(at(0, "X + Y"), x);
    assert.equal(at(0, "p.X", 2), x);
    assert.equal(at(0, "new Point", 4), at(0, "Point(int"));
});

test("XML docs follow imported functions and parameter references", () => {
    const { at } = project(
        'namespace Rules {\r\n/// <summary>Heal <paramref name="amount"/> &amp; clamp.</summary>\r\n' +
        '/// <param name="amount">Hit points.</param>\r\n/// <returns>New HP.</returns>\r\n' +
        'public int Heal(int amount) { return amount; } }',
        'namespace Game { using Rules; int F() => Heal(5); }');
    const node = at(1, "Heal(5)").node;
    assert.equal(node.documentation.text, "Heal amount & clamp.\n\namount — Hit points.\n\n↳ New HP.");
    assert.equal(require("../out/symbolIndex").declarationLabel(node), "public int Heal(int amount)");
    assert.equal(at(0, "amount;").node.documentation.text, "Hit points.");
});

test("documentation respects member selection and local shadowing", () => {
    const text = "namespace Test {\n/** Base player. */\nclass Base {\n// Stored.\npublic int score; }\n" +
        "class Player : Base { void Run() {\n/// Temporary.\nint score = 0; this.score = score; } } }";
    const source = indexSource("app", text);
    const refs = new References([source], hierarchy([source]));
    const start = text.indexOf("this.score");
    assert.equal(refs.completion(source, start, "Base").documentation.text, "Base player.");
    assert.equal(refs.completion(source, start, "score").documentation.text, "Temporary.");
    assert.equal(refs.completion(source, start, "score", "Player").documentation.text, "Stored.");
    assert.equal(refs.at("app", start + 5).node.documentation.text, "Stored.");
});

test("blank lines, trailing comments and strings do not document the next declaration", () => {
    const { at } = project('namespace Game {\n// Ignore.\n\nclass A {} // Ignore.\nclass B {}\n' +
        'string Name() => "/// Ignore";\nclass C {}\n/// <summary>unfinished\nclass D {} }');
    for (const name of ["A", "B", "C"]) assert.equal(at(0, "class " + name, 6).node.documentation, undefined);
    assert.match(at(0, "class D", 6).node.documentation.text, /unfinished/);
});
