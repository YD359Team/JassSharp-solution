import type { Declaration, Source, TypeRef } from "./symbolIndex";

export interface Binding {
    node: Declaration;
    source: Source;
    owner?: Binding;
    uses: Occurrence[];
    calls: Occurrence[];
}

export interface Occurrence {
    target: Binding;
    source: Source;
    start: number;
    end: number;
    caller?: Binding;
}

export function callable(binding: Binding): boolean {
    return ["method", "function", "constructor"].includes(binding.node.kind);
}

const keywords = new Set(("namespace using private public class readonly struct enum interface const constexpr delegate event static hook " +
    "new this base if else while do foreach for in return continue break true false null var nameof " +
    "void int float string bool code operator as is integer real boolean and end function goto local " +
    "nil not or repeat then until elseif self _ENV _G").split(" "));

function single<T>(entries: T[]): T | undefined {
    return entries.length === 1 ? entries[0] : undefined;
}

// All providers share a snapshot. Identically spelled declarations remain distinct objects.
export class References {
    readonly declarations: Binding[] = [];
    private byNode = new Map<Declaration, Binding>();
    private extensions = new Map<string, Binding[]>();
    private names = new Map<string, Binding[]>();
    private parents = new Map<Binding, Binding[]>();
    private sites = new Map<string, Occurrence[]>();

    constructor(sources: Source[], types: TypeRef[]) {
        const add = (source: Source, node: Declaration, owner?: Binding) => {
            const binding: Binding = { source, node, owner, uses: [], calls: [] };
            this.declarations.push(binding);
            if (node.extensionReceiver) {
                if (!this.extensions.has(node.name)) this.extensions.set(node.name, []);
                this.extensions.get(node.name)!.push(binding);
            }
            this.byNode.set(node, binding);
            if (!owner) {
                const key = source.root.name + "." + node.name;
                if (!this.names.has(key)) this.names.set(key, []);
                this.names.get(key)!.push(binding);
            }
            for (const child of node.children) add(source, child, binding);
        };
        for (const source of sources) for (const node of source.root.children) add(source, node);
        for (const t of types) this.parents.set(this.byNode.get(t.node)!, t.parents.map(p => this.byNode.get(p.node)!));
        for (const source of sources) this.scan(source);
    }

    private global(source: Source, name: string): Binding | undefined {
        if (name.includes(".")) return single(this.names.get(name) ?? []);
        const own = this.names.get(source.root.name + "." + name);
        if (own) return single(own);
        return single([...new Set(source.imports)].flatMap(ns => this.names.get(ns + "." + name) ?? []));
    }

    private member(type: Binding, name: string): Binding | undefined {
        let queue = [type];
        const seen = new Set<Binding>();
        while (queue.length) {
            const level = [...new Set(queue)].filter(t => !seen.has(t));
            const found: Declaration[] = [];
            for (const item of level) {
                seen.add(item);
                found.push(...item.node.children.filter(n => n.name === name && n.kind !== "constructor"));
            }
            if (found.length) return found.length === 1 ? this.byNode.get(found[0]) : undefined;
            queue = level.flatMap(t => this.parents.get(t) ?? []);
        }
        return undefined;
    }

    // Resolve completion candidates with the same scope and ambiguity rules as navigation.
    completion(source: Source, offset: number, name: string, receiver?: string): Declaration | undefined {
        if (receiver) {
            const type = this.global(source, receiver.split("<")[0]);
            return type && this.member(type, name)?.node;
        }
        const top = source.root.children.find(n => n.start <= offset && offset <= n.end);
        const owner = top && ["class", "struct", "interface"].includes(top.kind) ? top : undefined;
        const scope = owner ? owner.children.find(n => n.start <= offset && offset <= n.end) : top;
        const local = scope?.children.filter(n => n.name === name && n.scopeStart! <= offset && offset < n.scopeEnd!).pop();
        if (local) return local;
        const binding = owner && this.byNode.get(owner);
        const member = binding && this.member(binding, name);
        return (member ?? this.global(source, name))?.node;
    }

    private receiver(value: Binding): Binding | undefined {
        if (["class", "struct", "interface", "enum"].includes(value.node.kind)) return value;
        if (!["local", "parameter", "field", "property"].includes(value.node.kind)) return undefined;
        const type = value.node.detail.split(" ").pop()!.split("<")[0];
        return this.global(value.source, type);
    }

    private scan(source: Source) {
        const tokens = source.tokens;
        const text = (i: number) => tokens[i]?.text;
        const sites: Occurrence[] = [];
        this.sites.set(source.uri, sites);
        const bound = new Map<number, Binding>();
        const named = new Map<number, Binding>();
        const collect = (node: Declaration) => {
            named.set(node.nameStart, this.byNode.get(node)!);
            node.children.forEach(collect);
        };
        source.root.children.forEach(collect);
        let topIndex = 0, childIndex = 0;
        for (let i = 0; i < tokens.length; i++) {
            const token = tokens[i];
            if (token.kind !== "identifier") continue;
            const { start, end, text: name } = token;
            while (source.root.children[topIndex]?.end <= start) { topIndex++; childIndex = 0; }
            const top = source.root.children[topIndex];
            if (!top || top.start > start) continue;
            const outer = this.byNode.get(top)!;
            const type = ["class", "struct", "interface", "enum"].includes(top.kind) ? outer : undefined;
            while (top.children[childIndex]?.end <= start) childIndex++;
            const child = top.children[childIndex];
            const container = type && child && child.start <= start ? this.byNode.get(child)! : outer;
            const fn = callable(container) ? container : undefined;
            const declared = named.get(start);
            let target = declared;
            if (!target && name === "this" && type) { bound.set(i, type); continue; }
            if (!target && text(i - 1) === ".") {
                const receiver = bound.get(i - 2);
                if (receiver) {
                    const cls = this.receiver(receiver);
                    if (cls) target = this.member(cls, name);
                    if (!target && text(i + 1) === "(" && this.extensions.has(name) &&
                        ["parameter", "local", "field", "constant", "property"].includes(receiver.node.kind)) {
                        const type = receiver.node.detail.split(" ").pop();
                        const available = this.extensions.get(name)!.filter(b =>
                            b.source.root.name === source.root.name || source.imports.includes(b.source.root.name));
                        const exact = available.filter(b => b.node.extensionReceiver === type);
                        target = single(exact.length || type !== "int" ? exact :
                            available.filter(b => b.node.extensionReceiver === "float"));
                    }
                } else if (tokens[i - 2]?.kind === "identifier") {
                    let first = i - 2;
                    while (text(first - 1) === "." && tokens[first - 2]?.kind === "identifier") first -= 2;
                    const qualified = tokens.slice(first, i + 1).map(t => t.text).join("");
                    target = this.global(source, qualified);
                }
            } else if (!target && !keywords.has(name)) {
                const local = (container.node.kind === "property" ? container : fn)?.node.children.filter(v => v.name === name &&
                    v.scopeStart! <= start && start < v.scopeEnd!).pop();
                const isType = text(i - 1) === "new" || named.has(tokens[i + 1]?.start);
                if (!isType && local) target = this.byNode.get(local);
                else target = (!isType && type ? this.member(type, name) : undefined) ?? this.global(source, name);
            }
            if (!target) continue;
            bound.set(i, target);
            const site: Occurrence = { source, target, start, end };
            sites.push(site);
            if (declared) continue;
            target.uses.push(site);
            if (fn && text(i + 1) === "(") {
                const callee = target.node.kind === "class" || target.node.kind === "struct" ?
                    target.node.children.find(c => c.kind === "constructor") : target.node;
                const dest = callee && this.byNode.get(callee);
                if (dest && callable(dest)) {
                    site.caller = fn;
                    const call = dest === target ? site : { ...site, target: dest };
                    if (dest !== target) dest.uses.push(call);
                    fn.calls.push(call);
                }
            }
        }
    }

    at(uri: string, offset: number): Binding | undefined {
        const sites = this.sites.get(uri) ?? [];
        let lo = 0, hi = sites.length;
        while (lo < hi) {
            const mid = (lo + hi) >>> 1;
            if (sites[mid].end < offset) lo = mid + 1;
            else hi = mid;
        }
        const hit = sites[lo];
        return hit && hit.start <= offset ? hit.target : undefined;
    }

    // Only lexical renames are allowed. Stop if a capture or opaque reference could be missed.
    renameError(binding: Binding, replacement?: string): string | undefined {
        const { node, owner, source } = binding;
        if (!owner || !callable(owner) || !["local", "parameter"].includes(node.kind))
            return "JASS# can rename local variables and parameters only.";
        const body = source.tokens.filter(t => t.start >= owner.node.start && t.end <= owner.node.end);
        if (body.some((t, i) => t.text === "$" || t.text === "Lua" ||
            // An arrow directly after this method's parameter list belongs to the method.
            (t.text === ">" && body[i - 1]?.text === "=" && body[i - 2]?.end !== node.scopeStart)))
            return "Rename is unavailable in bodies with lambdas, interpolation or embedded Lua.";
        if (owner.node.children.some(v => v !== node && v.name === node.name))
            return "This name is shadowed in the same function.";
        if (body.some(t => t.kind === "identifier" && t.text === node.name &&
            t.start >= node.scopeStart! && t.start < node.scopeEnd! && !this.at(source.uri, t.start)))
            return "Some occurrences could not be resolved.";
        if (replacement !== undefined) {
            if (!/^[\p{L}_][\p{L}\p{Nd}_]*$/u.test(replacement) || keywords.has(replacement))
                return "Enter a valid, non-reserved JASS# identifier.";
            if (replacement !== node.name && body.some(t => t.kind === "identifier" && t.text === replacement))
                return "This name is already used in the function.";
        }
        return undefined;
    }
}
