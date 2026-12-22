const test = require("node:test");
const assert = require("node:assert/strict");
const { describeRawcode, importedNamespace, objectKinds } = require("../out/objectData");

test("rawcode details carry the catalog, ID and object kind", () => {
    assert.equal(describeRawcode("MapUnits", { name: "Guardian", id: "h001", kind: "Unit" }),
        "MapUnits.Guardian : const int = 'h001' (Unit)");
    assert.equal(objectKinds.length, 7);
});

test("qualified catalog completions respect imports", () => {
    assert.equal(importedNamespace("Warcraft3.Units", ["Warcraft3_Units"]), "Warcraft3_Units");
    assert.equal(importedNamespace("MapUnits", ["Other"]), undefined);
});
