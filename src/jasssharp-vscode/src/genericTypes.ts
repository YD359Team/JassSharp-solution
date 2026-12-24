// Types in the editor are source spellings. Keep nested type arguments intact.
export function constructedType(text: string) {
    const type = text.replace(/\s+/g, "");
    const open = type.indexOf("<");
    if (open < 1 || !type.endsWith(">")) return { name: type, args: [] as string[] };
    const args: string[] = [];
    let depth = 0, start = open + 1;
    for (let i = start; i < type.length - 1; i++) {
        if (type[i] === "<") depth++;
        else if (type[i] === ">") depth--;
        else if (!depth && type[i] === ",") {
            args.push(type.slice(start, i));
            start = i + 1;
        }
        if (depth < 0) return { name: type, args: [] as string[] };
    }
    args.push(type.slice(start, -1));
    if (depth || args.some(arg => !arg)) return { name: type, args: [] as string[] };
    return { name: type.slice(0, open), args };
}

export function specializeType(text: string, parameters: string[], args: string[]): string {
    if (!parameters.length || parameters.length !== args.length) return text;
    return text.replace(/\b[A-Za-z_]\w*(?:\.\w+)*\b/g, token => {
        const index = parameters.indexOf(token);
        return index < 0 ? token : args[index];
    });
}

export function createdType(expression: string): string | undefined {
    const match = /^new\s+([A-Za-z_]\w*(?:\.\w+)*(?:<[\w.\[\],<>\s]+>)?(?:\[\])*)/.exec(expression);
    return match?.[1].replace(/\s+/g, "");
}
