export interface RawcodeSymbol {
    name: string;
    id: string;
    kind?: string;
}

export const objectKinds = ["Unit", "Item", "Ability", "Buff", "Upgrade", "Doodad", "Destructible"];
const commonFields: Record<string, string[]> = {
    Int: ["rawcode field", "int value", "int level = 0", "int column = 0"],
    Real: ["rawcode field", "float value", "int level = 0", "int column = 0"],
    Unreal: ["rawcode field", "float value", "int level = 0", "int column = 0"],
    Text: ["rawcode field", "string value", "int level = 0", "int column = 0"]
};

export function objectFieldsFor(kind: string): Record<string, string[]> {
    const fields: Record<string, string[]> = {};
    if (["Unit", "Item", "Ability"].includes(kind)) fields.Name = ["string name"];
    if (kind === "Unit") {
        fields.Health = ["int hitPoints"];
        fields.Mana = ["int maxMana"];
        fields.Speed = ["int speed"];
        fields.GoldCost = ["int gold"];
        fields.LumberCost = ["int lumber"];
    }
    if (kind === "Ability") {
        fields.Levels = ["int count"];
        fields.ManaCost = ["int mana", "int level"];
        fields.Cooldown = ["float seconds", "int level"];
        fields.CastRange = ["float distance", "int level"];
        fields.Duration = ["float seconds", "int level"];
    }
    const count = ["Ability", "Upgrade", "Doodad"].includes(kind) ? 4 : 2;
    for (const [name, parameters] of Object.entries(commonFields)) fields[name] = parameters.slice(0, count);
    return fields;
}

export function describeRawcode(namespace: string, symbol: RawcodeSymbol): string {
    return namespace + "." + symbol.name + " : const int = '" + symbol.id + "'" +
        (symbol.kind ? " (" + symbol.kind + ")" : "");
}

export function importedNamespace(receiver: string, imports: string[]): string | undefined {
    const name = receiver.replace(/\./g, "_");
    return imports.includes(name) ? name : undefined;
}

export interface FieldHint {
    id: string;
    name: string;
    storage: "Int" | "Real" | "Unreal" | "Text";
    leveled: boolean;
    column: number;
}

export function fieldSnippet(hint: FieldHint): string | undefined {
    // Only fixed placeholders and validated rawcodes enter a VS Code snippet.
    if (!hint || !/^[A-Za-z0-9_]{4}$/.test(hint.id) ||
        !["Int", "Real", "Unreal", "Text"].includes(hint.storage) ||
        !Number.isSafeInteger(hint.column) || hint.column < 0 || typeof hint.leveled !== "boolean")
        return undefined;
    const value = hint.storage === "Text" ? '"${1}"' : hint.storage === "Int" ? "${1:0}" : "${1:0.0}";
    const level = hint.leveled ? ", ${2:1}" : hint.column ? ", 0" : "";
    const column = hint.column ? ", " + hint.column : "";
    return hint.storage + "('" + hint.id + "', " + value + level + column + ")";
}
