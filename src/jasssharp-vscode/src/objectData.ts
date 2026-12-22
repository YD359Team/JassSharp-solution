export interface RawcodeSymbol {
    name: string;
    id: string;
    kind?: string;
}

export const objectKinds = ["Unit", "Item", "Ability", "Buff", "Upgrade", "Doodad", "Destructible"];
export const objectFields: Record<string, string[]> = {
    Name: ["string name"], Health: ["int hitPoints"], Speed: ["int speed"], Levels: ["int count"],
    Int: ["rawcode field", "int value", "int level = 0", "int column = 0"],
    Real: ["rawcode field", "float value", "int level = 0", "int column = 0"],
    Unreal: ["rawcode field", "float value", "int level = 0", "int column = 0"],
    Text: ["rawcode field", "string value", "int level = 0", "int column = 0"]
};

export function describeRawcode(namespace: string, symbol: RawcodeSymbol): string {
    return namespace + "." + symbol.name + " : const int = '" + symbol.id + "'" +
        (symbol.kind ? " (" + symbol.kind + ")" : "");
}

export function importedNamespace(receiver: string, imports: string[]): string | undefined {
    const name = receiver.replace(/\./g, "_");
    return imports.includes(name) ? name : undefined;
}
