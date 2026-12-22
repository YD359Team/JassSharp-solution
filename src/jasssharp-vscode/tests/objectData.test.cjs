const test = require("node:test");
const assert = require("node:assert/strict");
const { describeRawcode, importedNamespace, objectKinds, objectFieldsFor } = require("../out/objectData");

test("rawcode details carry the catalog, ID and object kind", () => {
    assert.equal(describeRawcode("MapUnits", { name: "Guardian", id: "h001", kind: "Unit" }),
        "MapUnits.Guardian : const int = 'h001' (Unit)");
    assert.equal(objectKinds.length, 7);
});

test("qualified catalog completions respect imports", () => {
    assert.equal(importedNamespace("Warcraft3.Units", ["Warcraft3_Units"]), "Warcraft3_Units");
    assert.equal(importedNamespace("MapUnits", ["Other"]), undefined);
});

test("object completion suggests only helpers valid for the selected table", () => {
    const unit = objectFieldsFor("Unit");
    const spell = objectFieldsFor("Ability");
    assert.deepEqual(spell.Cooldown, ["float seconds", "int level"]);
    assert.deepEqual(spell.ManaCost, ["int mana", "int level"]);
    assert.equal(spell.Unreal.length, 4);
    assert.equal(unit.Unreal.length, 2);
    assert.deepEqual(unit.GoldCost, ["int gold"]);
    assert.equal(unit.Cooldown, undefined);
    assert.equal(spell.GoldCost, undefined);
    assert.equal(objectFieldsFor("Item").Mana, undefined);
});

test("SLK snippets include the right value, rank and data column", () => {
    const { fieldSnippet } = require("../out/objectData");
    const hint = { id: "Hbz2", name: "Data", storage: "Unreal", leveled: true, column: 2 };
    assert.equal(fieldSnippet(hint), "Unreal('Hbz2', ${1:0.0}, ${2:1}, 2)");
    assert.equal(fieldSnippet({ ...hint, id: "unam", storage: "Text", leveled: false, column: 0 }),
        "Text('unam', \"${1}\")");
    assert.equal(fieldSnippet({ ...hint, id: "a$01" }), undefined);
    assert.equal(fieldSnippet({ ...hint, storage: "unsupported" }), undefined);
});
