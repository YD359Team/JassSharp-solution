const test = require("node:test");
const assert = require("node:assert/strict");
const { constructedType, createdType, specializeType } = require("../out/genericTypes");
const { indexSource } = require("../out/symbolIndex");

test("generic arguments retain arrays, nested types and namespaces", () => {
    const type = createdType("new Pair<World.Unit[], Result<Dictionary<int, string>>>(items, response)");
    const { name, args } = constructedType(type);
    assert.equal(name, "Pair");
    assert.deepEqual(args, ["World.Unit[]", "Result<Dictionary<int,string>>"]);
    assert.equal(specializeType("Action<K, V, KV, X.K>", ["K", "V"], args),
        "Action<World.Unit[], Result<Dictionary<int,string>>, KV, X.K>");
    assert.equal(specializeType("Action<T>", ["T"], ["Box<T>"]), "Action<Box<T>>");
    assert.equal(createdType("new Core.Object[][]"), "Core.Object[][]");
    assert.deepEqual(constructedType("Pair<int, List<int>").args, []);
});

test("index preserves generic declarations, member ranges, bases and constructed locals", () => {
    const text = `namespace Model {
        class Pair<A, B> : IReading {
            public A First { get; }
            public B Read() => Second;
            B Second;
        }
        void Run() { var item = new Pair<string, Result<int>>(); }
    }`;
    const [pair, run] = indexSource("file", text).root.children;
    assert.equal(pair.name, "Pair");
    assert.equal(pair.detail, "<A,B>: IReading");
    assert.deepEqual(pair.bases, ["IReading"]);
    assert.deepEqual(pair.children.map(member => member.name), ["First", "Read", "Second"]);
    assert.equal(run.children[0].detail, "Pair<string,Result<int>>");
});
