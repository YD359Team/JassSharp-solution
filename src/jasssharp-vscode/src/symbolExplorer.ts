import * as vscode from "vscode";
import { Declaration, hierarchy, indexSource, Kind, Source, TypeRef } from "./symbolIndex";

const kinds: Record<Kind, vscode.SymbolKind> = {
    namespace: vscode.SymbolKind.Namespace, class: vscode.SymbolKind.Class,
    interface: vscode.SymbolKind.Interface, enum: vscode.SymbolKind.Enum,
    enumMember: vscode.SymbolKind.EnumMember, delegate: vscode.SymbolKind.Event,
    function: vscode.SymbolKind.Function, method: vscode.SymbolKind.Method,
    constructor: vscode.SymbolKind.Constructor, field: vscode.SymbolKind.Field,
    constant: vscode.SymbolKind.Constant, local: vscode.SymbolKind.Variable,
    parameter: vscode.SymbolKind.Variable
};

function position(source: Source, offset: number): vscode.Position {
    let lo = 0, hi = source.lines.length;
    while (lo + 1 < hi) {
        const mid = (lo + hi) >>> 1;
        if (source.lines[mid] > offset) hi = mid;
        else lo = mid;
    }
    return new vscode.Position(lo, offset - source.lines[lo]);
}

function ranges(source: Source, node: Declaration): [vscode.Range, vscode.Range] {
    return [new vscode.Range(position(source, node.start), position(source, node.end)),
        new vscode.Range(position(source, node.nameStart), position(source, node.nameEnd))];
}

function outline(source: Source, node: Declaration): vscode.DocumentSymbol {
    const symbol = new vscode.DocumentSymbol(node.name, node.detail, kinds[node.kind], ...ranges(source, node));
    symbol.children = node.children.map(child => outline(source, child));
    return symbol;
}

function typeItem({ source, node }: TypeRef): vscode.TypeHierarchyItem {
    return new vscode.TypeHierarchyItem(kinds[node.kind], node.name, source.root.name,
        vscode.Uri.parse(source.uri), ...ranges(source, node));
}

const excluded = "**/{bin,obj,.git,.vs,node_modules,packages,artifacts,dist,coverage}/**";
const isJass = (document: vscode.TextDocument) => document.languageId === "jasssharp";

function projectRoot(uri: vscode.Uri): vscode.Uri | undefined {
    const folder = vscode.workspace.getWorkspaceFolder(uri);
    if (!folder) return undefined;
    const index = uri.path.lastIndexOf("/src/");
    return index >= folder.uri.path.length ? uri.with({ path: uri.path.slice(0, index + 4) }) : folder.uri;
}

// Lazy per-source cache. Changes invalidate one entry, not every file in the workspace.
class ProjectIndex {
    private cache = new Map<string, Promise<Source | undefined>>();
    private files = new Map<string, Thenable<vscode.Uri[]>>();
    private snapshots = new Map<string, Promise<{ sources: Source[]; types: TypeRef[] }>>();

    invalidate(uri?: vscode.Uri, membership = false) {
        if (uri) this.cache.delete(uri.toString());
        else this.cache.clear();
        if (membership || !uri) this.files.clear();
        this.snapshots.clear();
    }

    read(uri: vscode.Uri): Promise<Source | undefined> {
        const key = uri.toString();
        let result = this.cache.get(key);
        if (!result) {
            const doc = vscode.workspace.textDocuments.find(d => d.uri.toString() === key);
            result = doc ? Promise.resolve(indexSource(key, doc.getText())) :
                Promise.resolve(vscode.workspace.fs.readFile(uri)).then(
                    data => indexSource(key, Buffer.from(data).toString("utf8").replace(/^\uFEFF/, "")),
                    () => undefined);
            this.cache.set(key, result);
        }
        return result;
    }

    project(uri: vscode.Uri) {
        const root = projectRoot(uri);
        const key = (root ?? uri).toString();
        let snapshot = this.snapshots.get(key);
        if (!snapshot) {
            snapshot = this.scan(root, uri);
            this.snapshots.set(key, snapshot);
        }
        return snapshot;
    }

    private async scan(root: vscode.Uri | undefined, active: vscode.Uri) {
        const files = new Map<string, vscode.Uri>();
        if (root) {
            const key = root.toString();
            if (!this.files.has(key)) this.files.set(key, vscode.workspace.findFiles(
                new vscode.RelativePattern(root, "**/*.w3js"), excluded));
            for (const uri of await this.files.get(key)!) {
                if (projectRoot(uri)?.toString() === key) files.set(uri.toString(), uri);
            }
        }
        files.set(active.toString(), active);
        const sources: Source[] = [];
        const entries = [...files.values()];
        for (let i = 0; i < entries.length; i += 16) {
            const batch = await Promise.all(entries.slice(i, i + 16).map(uri => this.read(uri)));
            for (const source of batch) if (source) sources.push(source);
        }
        sources.sort((a, b) => a.root.name.localeCompare(b.root.name) || a.uri.localeCompare(b.uri));
        return { sources, types: hierarchy(sources) };
    }
}

interface Row {
    source: Source;
    node: Declaration;
    type?: TypeRef;
    group?: "parents" | "children";
    link?: boolean;
    key: string;
}

export function registerSymbolExplorer(context: vscode.ExtensionContext) {
    const index = new ProjectIndex();
    const selector = { language: "jasssharp" };
    const changes = new vscode.EventEmitter<Row | undefined>();
    const current = () => vscode.window.activeTextEditor?.document;
    const provider: vscode.TreeDataProvider<Row> = {
        onDidChangeTreeData: changes.event,
        async getChildren(row) {
            if (!row) {
                const doc = current();
                if (!doc || !isJass(doc)) return [];
                const { sources } = await index.project(doc.uri);
                return sources.map(source => ({ source, node: source.root, key: source.uri }));
            }
            const { source, node, type, group } = row;
            if (row.link) return [];
            if (type && group) return type[group].map(t => ({ source: t.source, node: t.node, link: true,
                key: row.key + "/" + group + "/" + t.source.uri + "/" + t.node.nameStart }));
            const rows: Row[] = [];
            if (type?.parents.length) rows.push({ ...row, group: "parents" });
            if (type?.children.length) rows.push({ ...row, group: "children" });
            const occurrences = new Map<string, number>();
            function childKey(child: Declaration): string {
                const name = child.kind + ":" + child.name;
                const ordinal = occurrences.get(name) ?? 0;
                occurrences.set(name, ordinal + 1);
                return row!.key + "/" + name + "/" + ordinal;
            }
            if (node.kind === "namespace") {
                const { types } = await index.project(vscode.Uri.parse(source.uri));
                const byNode = new Map(types.map(t => [t.node, t]));
                for (const child of node.children) rows.push({ source, node: child, key: childKey(child), type: byNode.get(child) });
            } else {
                for (const child of node.children) rows.push({ source, node: child, key: childKey(child) });
            }
            return rows;
        },
        getTreeItem({ source, node, type, group, link, key }) {
            if (group) {
                const item = new vscode.TreeItem(group === "parents" ? "Base types" : "Derived types",
                    vscode.TreeItemCollapsibleState.Collapsed);
                item.id = key + "/" + group;
                item.iconPath = new vscode.ThemeIcon(group === "parents" ? "type-hierarchy-super" : "type-hierarchy-sub");
                return item;
            }
            const uri = vscode.Uri.parse(source.uri);
            const expand = node.kind === "namespace" && current()?.uri.toString() === source.uri;
            const expandable = !link && (node.children.length || type?.parents.length || type?.children.length);
            const item = new vscode.TreeItem(node.name, !expandable ? vscode.TreeItemCollapsibleState.None :
                expand ? vscode.TreeItemCollapsibleState.Expanded : vscode.TreeItemCollapsibleState.Collapsed);
            item.id = key;
            item.description = link ? source.root.name : node.kind === "namespace" ?
                vscode.workspace.asRelativePath(uri) : node.kind === "parameter" ? "param " + node.detail : node.detail;
            const icon = vscode.SymbolKind[kinds[node.kind]].replace(/([a-z])([A-Z])/g, "$1-$2").toLowerCase();
            item.iconPath = new vscode.ThemeIcon("symbol-" + icon);
            const selection = ranges(source, node)[1];
            item.tooltip = node.name + " " + node.detail + "\n" + vscode.workspace.asRelativePath(uri) + ":" + (selection.start.line + 1);
            item.command = { command: "vscode.open", title: "Go to declaration", arguments: [uri, { selection }] };
            return item;
        }
    };

    const related = async (item: vscode.TypeHierarchyItem, direction: "parents" | "children") => {
        const { types } = await index.project(item.uri);
        const ref = types.find(t => t.source.uri === item.uri.toString() && t.node.name === item.name);
        return ref?.[direction].map(typeItem) ?? [];
    };
    let timer: NodeJS.Timeout | undefined;
    function refresh(uri?: vscode.Uri, membership = false) {
        index.invalidate(uri, membership);
        if (timer) clearTimeout(timer);
        timer = setTimeout(() => changes.fire(undefined), 180);
    }
    const watcher = vscode.workspace.createFileSystemWatcher("**/*.w3js");
    context.subscriptions.push(
        changes, watcher, { dispose() { if (timer) clearTimeout(timer); } },
        vscode.window.registerTreeDataProvider("jasssharp.symbols", provider),
        vscode.commands.registerCommand("jasssharp.refreshSymbols", () => refresh()),
        vscode.commands.registerCommand("jasssharp.showSymbols", () => vscode.commands.executeCommand("jasssharp.symbols.focus")),
        vscode.languages.registerDocumentSymbolProvider(selector, {
            async provideDocumentSymbols(document) {
                const source = await index.read(document.uri);
                return source ? [outline(source, source.root)] : [];
            }
        }),
        vscode.languages.registerTypeHierarchyProvider(selector, {
            async prepareTypeHierarchy(document, pos) {
                const offset = document.offsetAt(pos);
                const { types } = await index.project(document.uri);
                const ref = types.find(t => t.source.uri === document.uri.toString() &&
                    t.node.start <= offset && offset < t.node.end);
                return ref ? typeItem(ref) : undefined;
            },
            provideTypeHierarchySupertypes: item => related(item, "parents"),
            provideTypeHierarchySubtypes: item => related(item, "children")
        }),
        vscode.window.onDidChangeActiveTextEditor(() => changes.fire(undefined)),
        vscode.workspace.onDidChangeWorkspaceFolders(() => refresh()),
        vscode.workspace.onDidChangeTextDocument(e => { if (isJass(e.document)) refresh(e.document.uri); }),
        vscode.workspace.onDidOpenTextDocument(d => { if (isJass(d)) refresh(d.uri); }),
        vscode.workspace.onDidCloseTextDocument(d => { if (isJass(d)) refresh(d.uri); }),
        watcher.onDidCreate(uri => refresh(uri, true)),
        watcher.onDidDelete(uri => refresh(uri, true)),
        watcher.onDidChange(uri => refresh(uri))
    );
}
