const test = require("node:test");
const assert = require("node:assert/strict");
const { statSync } = require("node:fs");
const { resolve } = require("node:path");
const { icon } = require("../package.json");

test("the extension icon fits the Marketplace 1024 KB limit", () => {
    const file = statSync(resolve(__dirname, "..", icon));
    assert.ok(file.isFile() && file.size > 0, `Missing or empty extension icon: ${icon}`);
    assert.ok(file.size <= 1024 * 1024, `${icon} is ${file.size} bytes. Maximum icon size is 1024 KB.`);
});
