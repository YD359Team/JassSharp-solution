const test = require("node:test");
const assert = require("node:assert/strict");
const { createRequire } = require("node:module");
const { readFileSync } = require("node:fs");
const vm = require("node:vm");

test("Explorer, Outline and Type Hierarchy share live definitions and navigation ranges", async () => {
    const uri = path => ({ path, toString: () => path, with: changes => uri(changes.path) });
    const subscription = { dispose() {} };
    const noop = () => subscription;
    const active = uri("/map/src/Hero.w3js");
    const parent = uri("/map/src/Base.w3js");
    let edits, tree, outline, hierarchy, definitions, references, rename, calls, lenses;
    let buffer = "namespace Units { using Core; class Hero : Base { void Run() { int speed = 5; Print(speed); this.Run(); } } }";
    const doc = { uri: active, languageId: "jasssharp", getText: () => buffer, offsetAt: p => p.character };
    const vscode = {
        Uri: { parse: uri }, RelativePattern: class {}, ThemeIcon: class {},
        Location: class { constructor(uri, range) { Object.assign(this, { uri, range }); } },
        WorkspaceEdit: class { changes = []; replace(uri, range, name) { this.changes.push({ uri, range, name }); } },
        CallHierarchyItem: class {
            constructor(kind, name, detail, uri, range, selectionRange) {
                Object.assign(this, { kind, name, detail, uri, range, selectionRange });
            }
        },
        CallHierarchyIncomingCall: class { constructor(from, fromRanges) { Object.assign(this, {from,fromRanges}); } },
        CallHierarchyOutgoingCall: class { constructor(to, fromRanges) { Object.assign(this, {to,fromRanges}); } },
        CodeLens: class { constructor(range, command) { Object.assign(this, {range,command}); } },
        Position: class { isEqual(other) { return this.line === other.line && this.character === other.character; } constructor(line, character) { Object.assign(this, { line, character }); } },
        Range: class { constructor(start, end) { Object.assign(this, { start, end }); } },
        DocumentSymbol: class { constructor(name) { this.name = name; } },
        TypeHierarchyItem: class { constructor(kind, name, detail, uri) { Object.assign(this, { name, uri }); } },
        SymbolKind: { Class: 4, 4: "Class" },
        TreeItem: class { constructor(label) { this.label = label; } },
        TreeItemCollapsibleState: { None: 0, Collapsed: 1, Expanded: 2 },
        EventEmitter: class { dispose() {} fire() {} },
        commands: { registerCommand: noop },
        window: {
            activeTextEditor: { document: doc }, onDidChangeActiveTextEditor: noop,
            registerTreeDataProvider: (_, provider) => { tree = provider; return subscription; }
        },
        languages: {
            registerDefinitionProvider: (_, p) => { definitions = p; return subscription; },
            registerReferenceProvider: (_, p) => { references = p; return subscription; },
            registerRenameProvider: (_, p) => { rename = p; return subscription; },
            registerCallHierarchyProvider: (_, p) => { calls = p; return subscription; },
            registerCodeLensProvider: (_, p) => { lenses = p; return subscription; },
            registerDocumentSymbolProvider: (_, provider) => { outline = provider; return subscription; },
            registerTypeHierarchyProvider: (_, provider) => { hierarchy = provider; return subscription; }
        },
        workspace: {
            getConfiguration: () => ({ get: (_, fallback) => fallback }),
            onDidChangeConfiguration: noop,
            textDocuments: [doc], asRelativePath: u => u.path,
            getWorkspaceFolder: () => ({ uri: uri("/map") }),
            findFiles: async () => [parent, active, uri("/map/subproject/src/Base.w3js")],
            fs: { readFile: async () => Buffer.from("namespace Core {\r\n class Base {} }") },
            createFileSystemWatcher: () => ({ dispose() {}, onDidCreate: noop, onDidDelete: noop, onDidChange: noop }),
            onDidChangeTextDocument: handler => { edits = handler; return subscription; },
            onDidOpenTextDocument: noop, onDidCloseTextDocument: noop, onDidChangeWorkspaceFolders: noop
        }
    };
    const file = require.resolve("../out/symbolExplorer");
    const exports = {};
    const local = createRequire(file);
    vm.runInNewContext(readFileSync(file, "utf8"), {
        require: id => id === "vscode" ? vscode : local(id), exports, Buffer, setTimeout, clearTimeout
    });
    const context = { subscriptions: [] };
    exports.registerSymbolExplorer(context);
    try {
        const speed = { character: buffer.lastIndexOf("speed") };
        const go = await definitions.provideDefinition(doc, speed);
        assert.equal(go.range.start.character, buffer.indexOf("speed"));
        assert.equal((await references.provideReferences(doc, speed, { includeDeclaration: true })).length, 2);
        const renamed = await rename.provideRenameEdits(doc, speed, "velocity");
        assert.equal(renamed.changes.length, 2);
        await assert.rejects(() => rename.provideRenameEdits(doc, speed, "Run"));
        const run = await calls.prepareCallHierarchy(doc, { character: buffer.indexOf("Run") });
        assert.equal((await calls.provideCallHierarchyIncomingCalls(run))[0].from.name, "Run");
        assert.equal((await calls.provideCallHierarchyOutgoingCalls(run))[0].to.name, "Run");
        assert.equal((await lenses.provideCodeLenses(doc, {}))[0].command.title, "1 reference");
        const roots = await tree.getChildren();
        assert.equal(roots.length, 2);
        const [hero] = await tree.getChildren(roots.find(r => r.node.name === "Units"));
        const stableId = tree.getTreeItem(hero).id;
        assert.ok(stableId);
        const [parents, method] = await tree.getChildren(hero);
        assert.equal(method.node.name, "Run");
        const [base] = await tree.getChildren(parents);
        const jump = tree.getTreeItem(base).command;
        assert.equal(jump.command, "vscode.open");
        assert.equal(jump.arguments[0].path, parent.path);
        assert.equal(jump.arguments[1].selection.start.line, 1);
        assert.equal(jump.arguments[1].selection.start.character, 7);
        const current = await hierarchy.prepareTypeHierarchy(doc, { character: buffer.indexOf("Hero") });
        const [supertype] = await hierarchy.provideTypeHierarchySupertypes(current);
        assert.equal(supertype.name, "Base");
        assert.equal((await hierarchy.provideTypeHierarchySubtypes(supertype))[0].name, "Hero");
        buffer = buffer.replace("speed", "damage").replace(" : Base", "");
        edits({ document: doc });
        const updated = (await tree.getChildren()).find(r => r.node.name === "Units");
        assert.equal(tree.getTreeItem((await tree.getChildren(updated))[0]).id, stableId);
        const [ns] = await outline.provideDocumentSymbols(doc);
        assert.equal(ns.children[0].children[0].children[0].name, "damage");
        assert.equal((await hierarchy.provideTypeHierarchySubtypes(supertype)).length, 0);
    } finally {
        for (const item of context.subscriptions) item.dispose();
    }
});
