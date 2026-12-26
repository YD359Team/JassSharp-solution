// Build IntelliSense data from the same sources embedded in the compiler.
const fs = require("node:fs");
const path = require("node:path");
const { indexSource, extensionSignatures } = require("../out/symbolIndex");
const dir = path.join(__dirname, "../../../standard-library");
const modules = fs.readdirSync(dir).filter(name => name.endsWith(".w3js")).sort()
    .map(name => indexSource(name, fs.readFileSync(path.join(dir, name), "utf8"))).filter(Boolean);
const methods = extensionSignatures(modules);
fs.writeFileSync(path.join(__dirname, "../out/extensionMethods.json"), JSON.stringify(methods));
