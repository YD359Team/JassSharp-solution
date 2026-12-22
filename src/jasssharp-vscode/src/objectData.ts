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
