export interface LexToken {
    kind: "identifier" | "number" | "string" | "comment" | "punctuation";
    text: string;
    start: number;
    end: number;
}

export function tokenize(text: string): LexToken[] {
    const result: LexToken[] = [];
    let i = 0;
    while (i < text.length) {
        const start = i;
        const ch = text[i], next = text[i + 1];
        if (/\s/.test(ch)) { i++; continue; }
        if (ch === "/" && next === "/") {
            i += 2;
            while (i < text.length && text[i] !== "\n") i++;
            result.push({ kind: "comment", text: text.slice(start, i), start, end: i });
            continue;
        }
        if (ch === "/" && next === "*") {
            i += 2;
            while (i < text.length && !(text[i] === "*" && text[i + 1] === "/")) i++;
            i = Math.min(text.length, i + 2);
            result.push({ kind: "comment", text: text.slice(start, i), start, end: i });
            continue;
        }
        if (text.startsWith('"""', i)) {
            const close = text.indexOf('"""', i + 3);
            i = close < 0 ? text.length : close + 3;
            result.push({ kind: "string", text: text.slice(start, i), start, end: i });
            continue;
        }
        if (ch === '"' || ch === "'") {
            const quote = ch;
            i++;
            let escaped = false;
            while (i < text.length) {
                const current = text[i++];
                if (escaped) escaped = false;
                else if (current === "\\") escaped = true;
                else if (current === quote) break;
            }
            result.push({ kind: "string", text: text.slice(start, i), start, end: i });
            continue;
        }
        if (/[\p{L}_$]/u.test(ch)) {
            i++;
            while (i < text.length && /[\p{L}\p{Nd}_$]/u.test(text[i])) i++;
            result.push({ kind: "identifier", text: text.slice(start, i), start, end: i });
            continue;
        }
        if (/\d/.test(ch)) {
            // Keep the member access in 3.Ticks() separate from the literal.
            const number = /^(?:0[xX][a-fA-F0-9]+|\d+(?:\.\d+)?(?:[eE][+-]?\d+)?)/.exec(text.slice(i))!;
            i += number[0].length;
            result.push({ kind: "number", text: text.slice(start, i), start, end: i });
            continue;
        }
        result.push({ kind: "punctuation", text: ch, start, end: ++i });
    }
    return result;
}

export type Kind = "namespace" | "class" | "struct" | "interface" | "enum" | "enumMember" | "delegate" |
    "function" | "method" | "constructor" | "event" | "property" | "field" | "constant" | "parameter" | "local";

export interface Declaration {
    documentation?: DocComment;
    kind: Kind;
    name: string;
    detail: string;
    start: number;
    end: number;
    nameStart: number;
    nameEnd: number;
    children: Declaration[];
    bases: string[];
    positional?: boolean;
    initializerAccess?: "public" | "private";
    extensionReceiver?: string;
    scopeStart?: number;
    scopeEnd?: number;
}

export interface Source {
    uri: string;
    root: Declaration;
    imports: string[];
    lines: number[];
    tokens: LexToken[];
}

const modifiers = new Set(["readonly", "public", "private", "static", "hook", "const", "constexpr", "delegate"]);
const statements = new Set(["return", "break", "continue", "else", "do", "while", "for", "foreach",
    "if", "new", "this", "in", "using", "namespace", "class", "readonly", "struct", "interface", "enum"]);

export interface DocComment {
    text: string;
    parameters: Record<string, string>;
}

// XML-style fragments are text only. Never load external entities, HTML or links.
function parseDocumentation(lines: string[]): DocComment | undefined {
    const raw = lines.join("\n").trim();
    if (!raw) return undefined;
    const clean = (value: string) => value
        .replace(/<(?:paramref|see)\s+(?:name|cref)\s*=\s*["']([^"']+)["']\s*\/>/gi, "$1")
        .replace(/<\/?(?:summary|remarks|returns|value|c|code|para)>/gi, " ")
        .replace(/&lt;/g, "<").replace(/&gt;/g, ">").replace(/&quot;/g, '"')
        .replace(/&apos;/g, "'").replace(/&amp;/g, "&").replace(/\s+/g, " ").trim();
    const parameters: Record<string, string> = Object.create(null);
    const parts: string[] = [];
    const tags = /<(summary|remarks|returns|value|param|typeparam)\b([^>]*)>([\s\S]*?)<\/\1\s*>/gi;
    let last = 0;
    for (const match of raw.matchAll(tags)) {
        parts.push(clean(raw.slice(last, match.index)));
        last = match.index! + match[0].length;
        const kind = match[1].toLowerCase();
        const body = clean(match[3]);
        const name = /\bname\s*=\s*["']([^"']+)["']/i.exec(match[2])?.[1];
        if ((kind === "param" || kind === "typeparam") && name) {
            if (kind === "param") parameters[name] = body;
            parts.push(name + " — " + body);
        } else parts.push(kind === "returns" ? "↳ " + body : body);
    }
    parts.push(clean(raw.slice(last)));
    const text = parts.filter(Boolean).join("\n\n");
    return text ? { text, parameters } : undefined;
}

// Only adjacent standalone comments describe a declaration. A blank line or
// trailing comment on the previous statement breaks the association.
function declarationComments(text: string, tokens: LexToken[]) {
    const docs = new Map<number, DocComment>();
    let pending: string[] = [], previous = 0;
    for (const token of tokens) {
        const gap = text.slice(previous, token.start);
        if (/\n[^\n]*\n/.test(gap)) pending = [];
        if (token.kind === "comment") {
            if (previous !== 0 && !gap.includes("\n")) pending = [];
            else if (token.text.startsWith("//")) pending.push(token.text.replace(/^\/\/\/?\s*/, ""));
            else pending.push(token.text.slice(2, -2).replace(/^\s*\* ?/gm, "").trim());
        } else if (pending.length) {
            const doc = parseDocumentation(pending);
            if (doc) docs.set(token.start, doc);
            pending = [];
        }
        previous = token.end;
    }
    return docs;
}

export function declarationLabel(node: Declaration) {
    if (["function", "method", "delegate", "constructor"].includes(node.kind)) {
        const [params, prefix] = node.detail.split(" · ");
        return (prefix ? prefix + " " : "") + node.name + params;
    }
    if (["class", "interface", "struct", "enum", "namespace"].includes(node.kind))
        return (node.kind === "struct" ? "readonly struct" : node.kind) + " " + node.name + node.detail;
    return (node.detail ? node.detail + " " : "") + node.name;
}

// Keep UTF-16 offsets in the same coordinate system as TextDocument. No compiler process
// or well-formed closing brace is required while a declaration is being edited.
export function indexSource(uri: string, text: string): Source | undefined {
    const all = tokenize(text);
    const documentation = declarationComments(text, all);
    const tokens = all.filter(t => t.kind !== "comment");
    const at = (i: number) => tokens[i]?.text ?? "";
    const id = (i: number) => tokens[i]?.kind === "identifier";
    const start = (i: number) => tokens[i]?.start ?? text.length;
    const end = (i: number) => tokens[i]?.end ?? text.length;
    const join = (a: number, b: number) => tokens.slice(a, b).map(t => t.text).join("");
    const pairs = new Map<number, number>();
    const stacks = new Map<string, number[]>([["(", []], ["{", []], ["[", []]]);
    const open = new Map([[")", "("], ["}", "{"], ["]", "["]]);
    tokens.forEach((token, i) => {
        stacks.get(token.text)?.push(i);
        const match = stacks.get(open.get(token.text) ?? "")?.pop();
        if (match !== undefined) pairs.set(match, i);
    });
    const dotted = (i: number) => {
        while (at(i + 1) === "." && id(i + 2)) i += 2;
        return i + 1;
    };
    function typeEnd(i: number): number {
        let j = dotted(i);
        if (at(j) === "<") {
            let depth = 1;
            for (j++; j < tokens.length && depth; j++) {
                if (at(j) === "<") depth++;
                else if (at(j) === ">") depth--;
                else if (!id(j) && ![",", ".", "[", "]"].includes(at(j))) return i;
            }
            if (depth) return i;
        }
        while (at(j) === "[" && at(j + 1) === "]") j += 2;
        return j;
    }
    function decl(kind: Kind, first: number, name: number, last: number, detail = "", nameLast = name): Declaration {
        return { kind, name: join(name, nameLast + 1), detail, documentation: documentation.get(start(first)), start: start(first), end: end(last),
            nameStart: start(name), nameEnd: end(nameLast), children: [], bases: [] };
    }
    function variables(owner: Declaration, from: number, limit: number, params: boolean) {
        const scopes = [limit];
        for (let i = from; i < limit; i++) {
            if (at(i) === "{") scopes.push(pairs.get(i) ?? limit);
            if (at(i) === "}" && scopes.length > 1) scopes.pop();
            const receiver = params && i === from && at(i) === "this" && owner.kind === "method";
            if (!id(i) || !receiver && statements.has(at(i))) continue;
            if (params ? i !== from && at(i - 1) !== "," :
                !["{", "}", ";"].includes(at(i - 1)) &&
                !(at(i - 1) === "(" && ["for", "foreach"].includes(at(i - 2)))) continue;
            const first = i;
            if (receiver || !params && at(i) === "constexpr") i++;
            const n = typeEnd(i);
            if (n <= i || n >= limit || !id(n)) continue;
            if (!params && ![";", "=", "in", "}", ""].includes(at(n + 1))) continue;
            let type = join(i, n);
            if (type === "var" && at(n + 1) === "=" && at(n + 2) === "new" && id(n + 3))
                type = join(n + 3, typeEnd(n + 3)) || type;
            if (receiver) owner.extensionReceiver = type;
            const variable = decl(params ? "parameter" : "local", first, n, n, type);
            const description = params && owner.documentation?.parameters[variable.name];
            if (description) variable.documentation = { text: description, parameters: {} };
            const loop = !params && at(first - 1) === "(" ? pairs.get(first - 1) : undefined;
            const block = loop === undefined ? undefined : pairs.get(loop + 1);
            variable.scopeStart = params ? end(limit) :
                loop !== undefined && at(i - 2) === "foreach" ? end(loop) : end(n);
            variable.scopeEnd = params ? owner.end : start(block ?? scopes[scopes.length - 1]);
            owner.children.push(variable);
            i = n;
        }
    }
    function terminator(i: number, limit: number, delimiter: string): number {
        while (i < limit && at(i) !== delimiter) i = (pairs.get(i) ?? i) + 1;
        return Math.min(i, limit - 1);
    }
    const imports: string[] = [];
    function members(owner: Declaration, from: number, limit: number) {
        for (let i = from; i < limit;) {
            const first = i;
            if (owner.kind === "enum" && id(i)) {
                const last = terminator(i, limit, ",");
                owner.children.push(decl("enumMember", i, i, last));
                i = last + 1;
                continue;
            }
            if (at(i) === "using" && id(i + 1)) {
                const after = dotted(i + 1);
                imports.push(join(i + 1, after));
                i = after;
                continue;
            }
            while (at(i) === "[" && pairs.has(i)) i = pairs.get(i)! + 1;
            const mods = new Set<string>();
            while (modifiers.has(at(i))) mods.add(at(i++));
            // Native Warcraft event handles (event handle, event Get()) remain ordinary members.
            const isEvent = (owner.kind === "class" || owner.kind === "struct" || owner.kind === "interface") && at(i) === "event" && id(i + 1) && id(typeEnd(i + 1));
            if (isEvent) i++;
            const keyword = at(i);
            if (owner.kind === "namespace" && (keyword === "class" || keyword === "struct" || keyword === "interface" || keyword === "enum") && id(i + 1)) {
                const n = i + 1;
                i += 2;
                const typeStart = i;
                if (keyword === "class" && at(i) === "<") {
                    const after = typeEnd(n);
                    if (after > i) i = after;
                }
                const primary = keyword === "struct" && at(i) === "(" ? pairs.get(i) : undefined;
                if (primary !== undefined) i = primary + 1;
                const parameters = primary === undefined ? join(typeStart, i) : text.slice(start(typeStart), end(primary));
                const bases: string[] = [];
                while ([":", ","].includes(at(i)) && id(i + 1)) {
                    const next = dotted(i + 1);
                    bases.push(join(i + 1, next));
                    i = next;
                }
                const body = at(i) === "{";
                const last = body ? pairs.get(i) ?? limit : at(i) === ";" ? i : i - 1;
                const child = decl(keyword, first, n, last, parameters + (bases.length ? ": " + bases.join(", ") : ""));
                child.bases = bases;
                if (primary !== undefined) {
                    variables(child, typeStart + 1, primary, true);
                    for (const component of child.children) {
                        component.kind = "property";
                        component.positional = true;
                        delete component.scopeStart;
                        delete component.scopeEnd;
                    }
                }
                owner.children.push(child);
                if (body) members(child, i + 1, last);
                i = last + 1;
                continue;
            }
            const destructor = keyword === "~" && at(i + 1) === owner.name;
            const ctor = (owner.kind === "class" || owner.kind === "struct") && keyword === owner.name && at(i + 1) === "(";
            if (!destructor && (!id(i) || statements.has(keyword))) { i = (pairs.get(i) ?? i) + 1; continue; }
            const n = ctor || destructor ? i : typeEnd(i);
            const type = ctor || destructor ? "" : join(i, n);
            let after = n + (destructor ? 2 : 1);
            if (at(n) === "operator") {
                while (after < limit && after <= n + 3 && at(after) !== "(") after++;
            }
            if ((!id(n) && !destructor) || after > limit) { i++; continue; }
            const prefix = [...mods].filter(m => m !== "delegate" && m !== "const").join(" ");
            const detail = [prefix, type].filter(Boolean).join(" ");
            if (at(after) === "(") {
                const close = pairs.get(after) ?? limit;
                let body = close + 1;
                if (ctor && at(body) === ":" && ["base", "this"].includes(at(body + 1)) && at(body + 2) === "(")
                    body = (pairs.get(body + 2) ?? limit - 1) + 1;
                const block = at(body) === "{";
                const last = block ? pairs.get(body) ?? limit :
                    at(body) === "=" ? terminator(body, limit, ";") : Math.min(limit, close + Number(at(body) === ";"));
                const kind = mods.has("delegate") ? "delegate" : ctor ? "constructor" :
                    owner.kind === "namespace" ? "function" : "method";
                const item = decl(kind, first, n, last, detail, after - 1);
                variables(item, after + 1, close, true);
                if (!mods.has("static")) item.extensionReceiver = undefined;
                const signature = (item.extensionReceiver ? "this " : "") +
                    item.children.map(p => p.detail + " " + p.name).join(", ");
                item.detail = "(" + signature + ")" + (detail ? " · " + detail : "");
                if (block) variables(item, body + 1, last, false);
                owner.children.push(item);
                i = last + 1;
            } else if ((owner.kind === "class" || owner.kind === "struct" || owner.kind === "interface") && id(n) &&
                       (at(after) === "{" || (at(after) === "=" && at(after + 1) === ">"))) {
                const block = at(after) === "{";
                const last = block ? pairs.get(after) ?? limit : terminator(after, limit, ";");
                const property = decl("property", first, n, last, detail);
                if (block) {
                    variables(property, after + 1, last, false);
                    if (owner.kind === "class" && !mods.has("static")) {
                        for (let j = after + 1; j < last; j = (pairs.get(j) ?? j) + 1) {
                            if (at(j) === "set" && [";", "{", "="].includes(at(j + 1))) {
                                property.initializerAccess = mods.has("private") || at(j - 1) === "private" ? "private" : "public";
                                break;
                            }
                        }
                    }
                }
                owner.children.push(property);
                i = last + 1;
            } else if (id(n) && n > i && [";", "=", "}", ""].includes(at(after))) {
                const last = at(after) === "=" ? terminator(after, limit, ";") : at(after) === ";" ? after : n;
                const field = decl(isEvent ? "event" : mods.has("const") || mods.has("constexpr") ? "constant" : "field", first, n, last, detail);
                if (owner.kind === "class" && field.kind === "field" && !mods.has("static"))
                    field.initializerAccess = mods.has("private") ? "private" : "public";
                owner.children.push(field);
                i = last + 1;
            } else i++;
        }
    }
    const ns = tokens.findIndex(t => t.text === "namespace");
    if (ns < 0 || !id(ns + 1)) return undefined;
    const brace = dotted(ns + 1);
    const limit = pairs.get(brace) ?? tokens.length;
    const root = decl("namespace", ns, ns + 1, limit, "", brace - 1);
    if (at(brace) === "{") members(root, brace + 1, limit);
    const lines = [0];
    for (const match of text.matchAll(/\r\n|\n|\r/g)) lines.push(match.index! + match[0].length);
    return { uri, root, imports, lines, tokens };
}

export interface TypeRef {
    source: Source;
    node: Declaration;
    parents: TypeRef[];
    children: TypeRef[];
}

// Only bind unique names. An ambiguous import must never link to a random file.
export function hierarchy(sources: Source[]): TypeRef[] {
    const types: TypeRef[] = [];
    const byName = new Map<string, TypeRef[]>();
    for (const source of sources) {
        for (const node of source.root.children) {
            if (node.kind !== "class" && node.kind !== "struct" && node.kind !== "interface") continue;
            const type: TypeRef = { source, node, parents: [], children: [] };
            types.push(type);
            const key = source.root.name + "." + node.name;
            if (!byName.has(key)) byName.set(key, []);
            byName.get(key)!.push(type);
        }
    }
    for (const type of types) {
        for (const base of type.node.bases) {
            const lookup = (ns: string) => byName.get(ns + "." + base) ?? [];
            const own = lookup(type.source.root.name);
            const matches = base.includes(".") ? byName.get(base) ?? [] : own.length ? own :
                [...new Set(type.source.imports)].flatMap(lookup);
            if (matches.length !== 1 || matches[0] === type || type.parents.includes(matches[0])) continue;
            type.parents.push(matches[0]);
            matches[0].children.push(type);
        }
    }
    return types;
}

// Collect declarations from the current file, keeping only the nearest override.
// Signature help may run before the user finishes typing the argument list.
export function localSignatures(source: Source, offset: number, name: string, receiver?: string,
    mode: "static" | "instance" | "new" | "implicit" = "implicit") {
    const classes = source.root.children.filter(c => c.kind === "class" || c.kind === "struct");
    const find = (type: string) => classes.find(c => c.name === type || source.root.name + "." + c.name === type);
    const current = classes.find(c => c.start <= offset && offset <= c.end);
    let owner = receiver ? find(receiver) : current;
    const init = mode === "implicit" && (name === "this" || name === "base");
    if (init && name === "base") owner = find(current?.bases[0] ?? "");
    const constructors = init || mode === "new";
    const seen = new Set<Declaration>();
    const signatures = new Set<string>();
    const result: { owner: Declaration; member: Declaration; parameters: Declaration[] }[] = [];
    while (owner && !seen.has(owner)) {
        seen.add(owner);
        if (constructors && owner.kind === "struct") {
            const parameters = owner.children.filter(p => p.positional);
            if (parameters.length) {
                signatures.add(parameters.map(p => p.detail).join(","));
                result.push({ owner, member: owner, parameters });
            }
        }
        for (const member of owner.children) {
            if (constructors ? member.kind !== "constructor" : member.kind !== "method" || member.name !== name) continue;
            if (init && name === "this" && member.start <= offset && offset <= member.end) continue;
            const modifiers = member.detail.split(" · ")[1]?.split(" ") ?? [];
            if (owner !== current && modifiers.includes("private")) continue;
            if (mode === "static" && !modifiers.includes("static") || mode === "instance" && modifiers.includes("static")) continue;
            const parameters = member.children.filter(p => p.kind === "parameter");
            const key = parameters.map(p => p.detail).join(",");
            if (signatures.has(key)) continue;
            signatures.add(key);
            result.push({ owner, member, parameters });
        }
        if (constructors) break;
        owner = find(owner.bases[0] ?? "");
    }
    return result;
}

export interface ExtensionSignature {
    documentation?: DocComment;
    namespace: string;
    owner: string;
    receiver: string;
    name: string;
    ret: string;
    parameters: string[];
}

export function extensionSignatures(sources: Source[]): ExtensionSignature[] {
    const result: ExtensionSignature[] = [];
    for (const { root } of sources) {
        for (const owner of root.children) {
            if (owner.kind !== "class") continue;
            for (const member of owner.children) {
                if (!member.extensionReceiver) continue;
                result.push({
                    documentation: member.documentation, namespace: root.name, owner: owner.name, receiver: member.extensionReceiver, name: member.name,
                    ret: member.detail.split(" ").pop()!,
                    parameters: member.children.filter(p => p.kind === "parameter").slice(1).map(p => p.detail + " " + p.name)
                });
            }
        }
    }
    return result;
}

export function visibleExtensions(source: Source, receiver: string, methods: ExtensionSignature[]) {
    const type = receiver.replace(/\s+/g, "");
    return methods.filter(m => (m.namespace === source.root.name || source.imports.includes(m.namespace)) &&
        (m.receiver === type || type === "int" && m.receiver === "float"))
        .sort((a, b) => Number(b.receiver === type) - Number(a.receiver === type));
}

// Resolve the receiver before a trailing dot or a partially typed method name.
// Walk balanced arguments backwards so decimals and nested calls stay intact.
export function extensionChain(before: string) {
    if (!/\)\s*\.\s*[\p{L}\p{Nd}_]*$/u.test(before)) return undefined;
    const tokens = tokenize(before).filter(t => t.kind !== "comment");
    let i = tokens.length - 1;
    if (tokens[i]?.kind === "identifier") i--;
    if (tokens[i--]?.text !== ".") return undefined;
    const methods: string[] = [];
    while (tokens[i]?.text === ")") {
        let depth = 1;
        while (--i >= 0) {
            if (tokens[i].text === ")") depth++;
            if (tokens[i].text === "(" && --depth === 0) break;
        }
        if (depth || tokens[i - 1]?.kind !== "identifier" || tokens[i - 2]?.text !== ".") return undefined;
        methods.unshift(tokens[i - 1].text);
        i -= 3;
    }
    if (!methods.length || !["identifier", "number", "string"].includes(tokens[i]?.kind)) return undefined;
    let first = i;
    while (tokens[first - 1]?.text === "." && tokens[first - 2]?.kind === "identifier") first -= 2;
    return { receiver: tokens.slice(first, i + 1).map(t => t.text).join(""), methods };
}

// Generate the same short previews for project files and bundled sources.
// A namespace can be split over several embedded library files.
export interface ModuleInfo { name: string; symbols: string[] }

export function moduleCatalog(sources: Source[]): ModuleInfo[] {
    const names = new Map<string, Set<string>>();
    for (const { root } of sources) {
        const preview = names.get(root.name) ?? new Set<string>();
        names.set(root.name, preview);
        for (const child of root.children) {
            if (preview.size >= 5) break;
            if (["class", "struct", "interface", "function", "enum", "delegate"].includes(child.kind))
                preview.add(child.name);
        }
    }
    return [...names].map(([name, symbols]) => ({ name, symbols: [...symbols] }));
}

// Replace the whole dotted path, even when the cursor is midway through it.
// An unfinished import must not exclude itself from its own completion list.
export function usingContext(text: string, offset: number) {
    const lineStart = text.lastIndexOf("\n", offset - 1) + 1;
    const match = /\busing[ \t]+([\w.]*)$/.exec(text.slice(lineStart, offset));
    if (!match) return undefined;
    const keyword = lineStart + match.index;
    const start = offset - match[1].length;
    const end = offset + /^[\w.]*/.exec(text.slice(offset))![0].length;
    const tokens = tokenize(text).filter(t => t.kind !== "comment");
    const excluded = new Set<string>();
    let depth = 0, found = false;
    for (let i = 0; i < tokens.length; i++) {
        const token = tokens[i];
        if (token.text === "{") depth++;
        if (token.text === "}") depth--;
        if (token.start === keyword && token.text === "using") {
            if (depth !== 1) return undefined;
            found = true;
            continue;
        }
        if (!(depth === 0 && token.text === "namespace" || depth === 1 && token.text === "using")) continue;
        if (tokens[i + 1]?.kind !== "identifier" || tokens[i + 1].text === "using") continue;
        let name = tokens[i + 1].text;
        for (let j = i + 2; tokens[j]?.text === "." && tokens[j + 1]?.kind === "identifier"; j += 2)
            name += "." + tokens[j + 1].text;
        excluded.add(name);
    }
    if (!found) return undefined;
    const semicolon = tokens.find(t => t.start >= end)?.text === ";" ? "" : ";";
    return { start, end, prefix: match[1], excluded, semicolon };
}

export function moduleCompletions(context: NonNullable<ReturnType<typeof usingContext>>,
    project: ModuleInfo[], library: ModuleInfo[]) {
    const seen = new Set(context.excluded);
    const prefix = context.prefix.toLowerCase();
    const result: (ModuleInfo & { project: boolean })[] = [];
    for (const group of [project, library]) {
        for (const entry of group) {
            if (seen.has(entry.name) || !entry.name.toLowerCase().startsWith(prefix)) continue;
            seen.add(entry.name);
            result.push({ ...entry, project: group === project });
        }
    }
    return result;
}

// Only infer a constructor when its target is visible in the current source.
// Keep untyped locals and ambiguous calls unresolved while the user is typing.
export function targetNewType(source: Source, offset: number): string | undefined {
    const { tokens, root } = source;
    let i = tokens.length - 1;
    while (i >= 0 && tokens[i].start >= offset) i--;
    if (tokens[i]?.text !== "new") return undefined;
    const at = (j: number) => tokens[j]?.text;
    const start = tokens[i].start;
    const top = root.children.find(n => n.start <= start && start <= n.end);
    const fn = top?.kind === "class" || top?.kind === "struct" ?
        top.children.find(n => n.start <= start && start <= n.end) : top;
    if (!fn) return undefined;
    if (at(i - 1) === "=" && tokens[i - 2]?.kind === "identifier" && at(i - 3) !== ".") {
        const local = fn.children.filter(v => (v.kind === "local" || v.kind === "parameter") &&
            v.name === at(i - 2) && v.scopeStart! <= start && start < v.scopeEnd!).pop();
        if (local && local.detail !== "var") return local.detail;
    }
    if ((fn.kind === "function" || fn.kind === "method") &&
        (at(i - 1) === "return" || at(i - 2) === "=" && at(i - 1) === ">" && at(i - 3) === ")")) {
        const result = fn.detail.split(" · ")[1]?.split(" ").pop();
        if (result && result !== "void") return result;
    }
    return undefined;
}

const collectionNames = new Set(["List", "Queue", "Stack", "Dictionary", "ObservableCollection"]);

// Inspect the nearest open initializer, skipping nested constructors, calls and
// lambdas. The closing brace is often missing while the user is still typing.
export function initializerContext(source: Source, offset: number) {
    const tokens = source.tokens;
    const at = (i: number) => tokens[i]?.text;
    let i = tokens.length - 1;
    while (i >= 0 && tokens[i].start >= offset) i--;
    if (tokens[i]?.kind === "identifier") i--;
    if (at(i) !== "{" && at(i) !== ",") return undefined;
    const assigned = new Set<string>();
    let depth = 0;
    for (; i >= 0; i--) {
        const token = at(i);
        if (token === "{" && depth === 0) break;
        if ([")", "]", "}"].includes(token)) depth++;
        if (["(", "[", "{"].includes(token) && --depth < 0) return undefined;
        if (depth === 0 && token === ";") return undefined;
        if (depth === 0 && token === "=" && tokens[i - 1]?.kind === "identifier" &&
            [",", "{"].includes(at(i - 2))) assigned.add(at(i - 1));
    }
    if (i <= 0) return undefined;
    i--;
    function skipPair(close: string, open: string) {
        if (at(i) !== close) return;
        let level = 1;
        while (--i >= 0) {
            if (at(i) === close) level++;
            if (at(i) === open && --level === 0) { i--; break; }
        }
    }
    skipPair(")", "(");
    if (at(i) === "new") {
        const target = targetNewType(source, tokens[i].end);
        if (!target || target.endsWith("[]")) return undefined;
        const name = target.split("<")[0];
        if (collectionNames.has(name)) return undefined;
        return { name, assigned, offset };
    }
    skipPair(">", "<");
    if (tokens[i]?.kind !== "identifier") return undefined;
    let name = at(i);
    while (at(i - 1) === "." && tokens[i - 2]?.kind === "identifier") {
        i -= 2;
        name = at(i) + "." + name;
    }
    if (at(i - 1) !== "new" || collectionNames.has(name))
        return undefined;
    return { name, assigned, offset };
}

export function initializerMembers(source: Source, types: TypeRef[], context: NonNullable<ReturnType<typeof initializerContext>>) {
    const { name, assigned, offset } = context;
    const local = types.filter(t => t.source.root.name === source.root.name && t.node.name === name);
    const matches = local.length ? local : types.filter(t => name.includes(".") ?
        t.source.root.name + "." + t.node.name === name :
        source.imports.includes(t.source.root.name) && t.node.name === name);
    if (matches.length !== 1) return [];
    const result: Declaration[] = [];
    const visited = new Set<TypeRef>();
    let current: TypeRef | undefined = matches[0];
    while (current && !visited.has(current) && current.node.kind === "class") {
        visited.add(current);
        const inside = current.source.uri === source.uri && current.node.start <= offset && offset <= current.node.end;
        for (const member of current.node.children) {
            if (member.initializerAccess && (member.initializerAccess === "public" || inside) &&
                !assigned.has(member.name)) result.push(member);
        }
        current = current.parents.find(parent => parent.node.kind === "class");
    }
    return result;
}
