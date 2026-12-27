import { constructedType, createdType, specializeType } from "./genericTypes";
import { declarationLabel, targetNewType, initializerContext, initializerMembers, usingContext, moduleCompletions, moduleCatalog, ModuleInfo, tokenize, indexSource, localSignatures, extensionChain, visibleExtensions, ExtensionSignature } from "./symbolIndex";
import type { ProjectIndex } from "./symbolExplorer";
import * as vscode from "vscode";
import { execFile } from "child_process";
import * as path from "path";
import { existsSync } from "fs";
import { MEMBERS, HANDLE_TYPES } from "./members";
import { CONSTANTS } from "./constants";
import { NATIVES } from "./completion";

import { FieldHint, fieldSnippet, RawcodeSymbol, describeRawcode, importedNamespace, objectFieldsFor, objectKinds } from "./objectData";

interface NamespaceSymbols {
    rawcodes?: RawcodeSymbol[];
    classes: string[];
    interfaces: string[];
    functions: string[];
    consts: string[];
    fields: string[];
}

interface SymbolsResult {
    namespaces: Record<string, NamespaceSymbols>;
    currentImports: string[];
}

interface FunctionInfo {
    name: string;
    returnType: string;
    parameters: string[];
    signature: string;
    offset: number;
    isMethod: boolean;
    bodyStart?: number;
    bodyEnd?: number;
}

interface VariableInfo {
    name: string;
    type: string;
    offset: number;
    isParameter: boolean;
    scopeStart?: number;
    scopeEnd?: number;
}

interface ClassInfo {
    typeParameters: string[];
    name: string;
    start: number;
    bodyStart: number;
    bodyEnd: number;
}

const BITWISE_OPERATORS = [
    { token: "<<", detail: "Bitwise left shift (32-bit int)", documentation: "Shifts the 32-bit integer left; vacant low bits are filled with zeroes." },
    { token: ">>", detail: "Logical right shift (32-bit int)", documentation: "Shifts the 32-bit integer right; vacant high bits are filled with zeroes." },
    { token: "&", detail: "Bitwise AND (int, int)", documentation: "Returns one where both operand bits are one." },
    { token: "^", detail: "Bitwise XOR (int, int)", documentation: "Returns one where operand bits differ. Compiles to Lua's native tilde operator." },
    { token: "|", detail: "Bitwise OR (int, int)", documentation: "Returns one where at least one operand bit is one." },
    { token: "<<=", detail: "Compound left shift assignment", documentation: "Equivalent to value = value << amount." },
    { token: ">>=", detail: "Compound right shift assignment", documentation: "Equivalent to value = value >> amount." },
    { token: "&=", detail: "Compound AND assignment", documentation: "Equivalent to value = value & mask." },
    { token: "^=", detail: "Compound XOR assignment", documentation: "Equivalent to value = value ^ mask." },
    { token: "|=", detail: "Compound OR assignment", documentation: "Equivalent to value = value | mask." }
] as const;

const KEYWORDS = new Set([
    "namespace", "using", "readonly", "struct", "class", "interface", "enum", "const", "constexpr", "public", "private", "static", "event", "delegate",
    "void", "int", "integer", "float", "real", "bool", "boolean", "string", "code",
    "new", "this", "if", "else", "do", "while", "for", "foreach", "return", "break", "continue",
    "true", "false", "null", "var", "in", "is", "as", "get", "set"
]);

const PRIMITIVE_TYPES = new Set(["void", "int", "integer", "float", "real", "bool", "boolean", "string", "code"]);
const STANDARD_LIBRARY_MEMBERS: Record<string, Array<{ name: string; ret: string; kind: "Method" | "Property" | "Event"; parameters: string[] }>> = {
    TileCoord: [
        { name: "X", ret: "int", kind: "Property", parameters: [] },
        { name: "Y", ret: "int", kind: "Property", parameters: [] },
        { name: "Offset", ret: "TileCoord", kind: "Method", parameters: ["int dx", "int dy"] },
        { name: "ManhattanDistance", ret: "int", kind: "Method", parameters: ["TileCoord other"] },
        { name: "IsAdjacent", ret: "bool", kind: "Method", parameters: ["TileCoord other"] }
    ],
    TileBounds: [
        { name: "Left", ret: "int", kind: "Property", parameters: [] },
        { name: "Top", ret: "int", kind: "Property", parameters: [] },
        { name: "Right", ret: "int", kind: "Property", parameters: [] },
        { name: "Bottom", ret: "int", kind: "Property", parameters: [] },
        { name: "IsEmpty", ret: "bool", kind: "Property", parameters: [] },
        { name: "Contains", ret: "bool", kind: "Method", parameters: ["TileCoord tile"] },
        { name: "Intersects", ret: "bool", kind: "Method", parameters: ["TileBounds other"] }
    ],
    Signal: [
        { name: "Raised", ret: "Action<T>", kind: "Event", parameters: [] },
        { name: "Subscribe", ret: "void", kind: "Method", parameters: ["Action<T> handler"] },
        { name: "Unsubscribe", ret: "void", kind: "Method", parameters: ["Action<T> handler"] },
        { name: "Emit", ret: "void", kind: "Method", parameters: ["T item"] }
    ],
    Pool: [
        { name: "Rent", ret: "T", kind: "Method", parameters: [] },
        { name: "Return", ret: "bool", kind: "Method", parameters: ["T item"] },
        { name: "Clear", ret: "void", kind: "Method", parameters: [] },
        { name: "Capacity", ret: "int", kind: "Property", parameters: [] },
        { name: "Count", ret: "int", kind: "Property", parameters: [] }
    ],
    Result: [
        { name: "Value", ret: "T", kind: "Property", parameters: [] },
        { name: "Error", ret: "string", kind: "Property", parameters: [] },
        { name: "IsSuccess", ret: "bool", kind: "Property", parameters: [] },
        { name: "ValueOr", ret: "T", kind: "Method", parameters: ["T fallback"] }
    ],
    ObservableValue: [
        { name: "Value", ret: "T", kind: "Property", parameters: [] },
        { name: "Changed", ret: "Action<T, T>", kind: "Event", parameters: [] }
    ],
    ObservableCollection: [
        { name: "CollectionChanged", ret: "Action<CollectionChange<T>>", kind: "Event", parameters: [] },
        { name: "Count", ret: "int", kind: "Property", parameters: [] },
        { name: "Add", ret: "void", kind: "Method", parameters: ["T item"] },
        { name: "Insert", ret: "void", kind: "Method", parameters: ["int index", "T item"] },
        { name: "Remove", ret: "bool", kind: "Method", parameters: ["T item"] },
        { name: "RemoveAt", ret: "void", kind: "Method", parameters: ["int index"] },
        { name: "IndexOf", ret: "int", kind: "Method", parameters: ["T item"] },
        { name: "Move", ret: "void", kind: "Method", parameters: ["int from", "int to"] },
        { name: "Clear", ret: "void", kind: "Method", parameters: [] }
    ],
    CollectionChange: [
        { name: "Kind", ret: "string", kind: "Property", parameters: [] },
        { name: "Index", ret: "int", kind: "Property", parameters: [] },
        { name: "OldIndex", ret: "int", kind: "Property", parameters: [] },
        { name: "OldItem", ret: "T", kind: "Property", parameters: [] },
        { name: "NewItem", ret: "T", kind: "Property", parameters: [] }
    ],
    INotifyPropertyChanged: [
        { name: "PropertyChanged", ret: "Action<string>", kind: "Event", parameters: [] }
    ],
    PropertyBinding: [
        { name: "Refresh", ret: "void", kind: "Method", parameters: [] },
        { name: "IsDisposed", ret: "bool", kind: "Method", parameters: [] },
        { name: "Dispose", ret: "void", kind: "Method", parameters: [] }
    ],
    GameTimer: [
        { name: "Tick", ret: "Action<GameTimer>", kind: "Event", parameters: [] },
        { name: "StartTicks", ret: "void", kind: "Method", parameters: ["float interval"] }
    ],
    ButtonFrame: [
        { name: "Clicked", ret: "Action<ButtonFrame, player>", kind: "Event", parameters: [] },
        { name: "ListenForClicks", ret: "void", kind: "Method", parameters: [] }
    ],
    SliderFrame: [
        { name: "ValueChanged", ret: "Action<SliderFrame, player, float>", kind: "Event", parameters: [] },
        { name: "ListenForChanges", ret: "bool", kind: "Method", parameters: [] }
    ],
    EditBoxFrame: [
        { name: "TextChanged", ret: "Action<EditBoxFrame, player, string>", kind: "Event", parameters: [] },
        { name: "ListenForChanges", ret: "bool", kind: "Method", parameters: [] }
    ],
    CheckBoxFrame: [
        { name: "CheckedChanged", ret: "Action<CheckBoxFrame, player, bool>", kind: "Event", parameters: [] },
        { name: "ListenForChanges", ret: "bool", kind: "Method", parameters: [] }
    ],
    UnitEvents: [
        { name: "Died", ret: "Action<UnitEvents, unit>", kind: "Event", parameters: [] },
        { name: "Damaged", ret: "Action<UnitEvents, unit, float>", kind: "Event", parameters: [] },
        { name: "LevelChanged", ret: "Action<UnitEvents, int>", kind: "Event", parameters: [] },
        { name: "AbilityCast", ret: "Action<UnitEvents, int, unit>", kind: "Event", parameters: [] },
        { name: "AbilityEffect", ret: "Action<UnitEvents, int, unit>", kind: "Event", parameters: [] },
        { name: "ListenForDeath", ret: "bool", kind: "Method", parameters: [] },
        { name: "ListenForDamage", ret: "bool", kind: "Method", parameters: [] },
        { name: "ListenForLevelChanges", ret: "bool", kind: "Method", parameters: [] },
        { name: "ListenForCasts", ret: "bool", kind: "Method", parameters: [] },
        { name: "ListenForEffects", ret: "bool", kind: "Method", parameters: [] },
        { name: "Handle", ret: "unit", kind: "Method", parameters: [] },
        { name: "IsDisposed", ret: "bool", kind: "Method", parameters: [] },
        { name: "Dispose", ret: "void", kind: "Method", parameters: [] }
    ],
    Ease: [
        { name: "Progress", ret: "float", kind: "Method", parameters: ["float elapsed", "float duration"] },
        { name: "InQuad", ret: "float", kind: "Method", parameters: ["float t"] },
        { name: "OutQuad", ret: "float", kind: "Method", parameters: ["float t"] },
        { name: "InOutCubic", ret: "float", kind: "Method", parameters: ["float t"] },
        { name: "InOutSine", ret: "float", kind: "Method", parameters: ["float t"] },
        { name: "OutBack", ret: "float", kind: "Method", parameters: ["float t"] }
    ],
    Stat: [
        { name: "BaseValue", ret: "float", kind: "Property", parameters: [] },
        { name: "Set", ret: "void", kind: "Method", parameters: ["int source", "float flat", "float percent", "float factor"] },
        { name: "Remove", ret: "bool", kind: "Method", parameters: ["int source"] },
        { name: "Value", ret: "float", kind: "Method", parameters: [] },
        { name: "Clamped", ret: "float", kind: "Method", parameters: ["float minimum", "float maximum"] }
    ],
    Timeline: [
        { name: "After", ret: "int", kind: "Method", parameters: ["float delay", "Action<int> callback"] },
        { name: "Every", ret: "int", kind: "Method", parameters: ["float period", "Action<int> callback"] },
        { name: "Cancel", ret: "bool", kind: "Method", parameters: ["int id"] },
        { name: "Clear", ret: "void", kind: "Method", parameters: [] },
        { name: "Advance", ret: "void", kind: "Method", parameters: ["float delta"] }
    ],
    EffectSet: [
        { name: "Apply", ret: "int", kind: "Method", parameters: ["int id", "float duration", "int maxStacks", "float period"] },
        { name: "Stacks", ret: "int", kind: "Method", parameters: ["int id"] },
        { name: "Remaining", ret: "float", kind: "Method", parameters: ["int id"] },
        { name: "Remove", ret: "bool", kind: "Method", parameters: ["int id"] },
        { name: "Advance", ret: "void", kind: "Method", parameters: ["float delta", "Action<int,int,int> onTick"] }
    ],
    PointGrid: [
        { name: "Set", ret: "void", kind: "Method", parameters: ["int id", "float x", "float y"] },
        { name: "Remove", ret: "bool", kind: "Method", parameters: ["int id"] },
        { name: "Within", ret: "List<int>", kind: "Method", parameters: ["float x", "float y", "float radius"] },
        { name: "Nearest", ret: "int", kind: "Method", parameters: ["float x", "float y", "float radius", "int fallback"] }
    ],
    GridPathfinder: [
        { name: "Cell", ret: "int", kind: "Method", parameters: ["int x", "int y"] },
        { name: "X", ret: "int", kind: "Method", parameters: ["int cell"] },
        { name: "Y", ret: "int", kind: "Method", parameters: ["int cell"] },
        { name: "SetBlocked", ret: "bool", kind: "Method", parameters: ["int cell", "bool value"] },
        { name: "Find", ret: "List<int>", kind: "Method", parameters: ["int start", "int goal"] }
    ],
    IntSignal: [
        { name: "Subscribe", ret: "int", kind: "Method", parameters: ["Action<int> handler"] },
        { name: "Once", ret: "int", kind: "Method", parameters: ["Action<int> handler"] },
        { name: "Unsubscribe", ret: "bool", kind: "Method", parameters: ["int token"] },
        { name: "Clear", ret: "void", kind: "Method", parameters: [] },
        { name: "Emit", ret: "void", kind: "Method", parameters: ["int value"] }
    ],
    StateGraph: [
        { name: "Allow", ret: "bool", kind: "Method", parameters: ["int source", "int target"] },
        { name: "CanChange", ret: "bool", kind: "Method", parameters: ["int target"] },
        { name: "TryChange", ret: "bool", kind: "Method", parameters: ["int target"] },
        { name: "Current", ret: "int", kind: "Method", parameters: [] },
        { name: "Previous", ret: "int", kind: "Method", parameters: [] },
        { name: "Elapsed", ret: "float", kind: "Method", parameters: [] },
        { name: "Advance", ret: "void", kind: "Method", parameters: ["float delta"] }
    ],
    LootTable: [
        { name: "Add", ret: "bool", kind: "Method", parameters: ["int id", "float weight"] },
        { name: "Roll", ret: "int", kind: "Method", parameters: ["RandomStream random", "int fallback"] }
    ],
    Aim2: [
        { name: "InCone", ret: "bool", kind: "Method", parameters: ["Vector2 origin", "Vector2 facing", "Vector2 point", "float range", "float degrees"] },
        { name: "SweptHit", ret: "bool", kind: "Method", parameters: ["Vector2 start", "Vector2 finish", "Vector2 center", "float radius"] },
        { name: "InterceptTime", ret: "float", kind: "Method", parameters: ["Vector2 origin", "Vector2 target", "Vector2 velocity", "float speed"] }
    ],
    Cooldown: [
        { name: "Remaining", ret: "float", kind: "Property", parameters: [] },
        { name: "TryStart", ret: "bool", kind: "Method", parameters: ["float duration"] },
        { name: "Ready", ret: "bool", kind: "Method", parameters: [] },
        { name: "Advance", ret: "void", kind: "Method", parameters: ["float delta"] },
        { name: "Reset", ret: "void", kind: "Method", parameters: [] }
    ],
    Interval: [
        { name: "Period", ret: "float", kind: "Property", parameters: [] },
        { name: "Elapsed", ret: "float", kind: "Property", parameters: [] },
        { name: "Advance", ret: "int", kind: "Method", parameters: ["float delta"] }
    ],
    RandomStream: [
        { name: "State", ret: "int", kind: "Property", parameters: [] },
        { name: "Next", ret: "int", kind: "Method", parameters: [] },
        { name: "NextFloat", ret: "float", kind: "Method", parameters: [] },
        { name: "Chance", ret: "bool", kind: "Method", parameters: ["float probability"] },
        { name: "Choose", ret: "bool", kind: "Method", parameters: ["float weight", "float previousTotal"] }
    ],
    Lua: [
        { name: "Raw", ret: "void", kind: "Method", parameters: ["string code"] }
    ],
    Color: [
        { name: "FromBytes", ret: "Color", kind: "Method", parameters: ["int red", "int green", "int blue", "int alpha"] },
        { name: "FromRgb", ret: "Color", kind: "Method", parameters: ["int red", "int green", "int blue"] },
        { name: "FromArgb", ret: "Color", kind: "Method", parameters: ["int argb"] },
        { name: "FromPercent", ret: "Color", kind: "Method", parameters: ["float red", "float green", "float blue", "float alpha"] },
        { name: "White", ret: "Color", kind: "Method", parameters: [] },
        { name: "Black", ret: "Color", kind: "Method", parameters: [] },
        { name: "Red", ret: "Color", kind: "Method", parameters: [] },
        { name: "Green", ret: "Color", kind: "Method", parameters: [] },
        { name: "Blue", ret: "Color", kind: "Method", parameters: [] },
        { name: "Transparent", ret: "Color", kind: "Method", parameters: [] },
        { name: "ApplyPlayerColorToUnit", ret: "void", kind: "Method", parameters: ["unit target", "playercolor color"] },
        { name: "ApplyPlayerColorToItem", ret: "void", kind: "Method", parameters: ["item target", "playercolor color"] },
        { name: "ApplyPlayerColorToDestructable", ret: "void", kind: "Method", parameters: ["destructable target", "playercolor color"] },
        { name: "ApplyPlayerColorToEffect", ret: "void", kind: "Method", parameters: ["effect target", "player owner"] },
        { name: "WithAlpha", ret: "Color", kind: "Method", parameters: ["float alpha"] },
        { name: "Lerp", ret: "Color", kind: "Method", parameters: ["Color other", "float amount"] },
        { name: "RedByte", ret: "int", kind: "Method", parameters: [] },
        { name: "GreenByte", ret: "int", kind: "Method", parameters: [] },
        { name: "BlueByte", ret: "int", kind: "Method", parameters: [] },
        { name: "AlphaByte", ret: "int", kind: "Method", parameters: [] },
        { name: "ToArgb", ret: "int", kind: "Method", parameters: [] },
        { name: "ToMarkup", ret: "string", kind: "Method", parameters: [] },
        { name: "WrapText", ret: "string", kind: "Method", parameters: ["string value"] },
        { name: "ApplyToUnitVertexColor", ret: "void", kind: "Method", parameters: ["unit target"] },
        { name: "ApplyToEffect", ret: "void", kind: "Method", parameters: ["effect target"] },
        { name: "ApplyToLightning", ret: "bool", kind: "Method", parameters: ["lightning target"] },
        { name: "ApplyToTextTag", ret: "void", kind: "Method", parameters: ["texttag target"] },
        { name: "ApplyToFrameText", ret: "void", kind: "Method", parameters: ["framehandle target"] },
        { name: "ApplyToFrameVertex", ret: "void", kind: "Method", parameters: ["framehandle target"] }
    ],
    FloatingTextTag: [
        { name: "SetText", ret: "void", kind: "Method", parameters: ["string value", "float size"] },
        { name: "SetPosition", ret: "void", kind: "Method", parameters: ["float x", "float y", "float z"] },
        { name: "AttachToUnit", ret: "void", kind: "Method", parameters: ["unit target", "float zOffset"] },
        { name: "SetVelocity", ret: "void", kind: "Method", parameters: ["float x", "float y"] },
        { name: "SetColor", ret: "void", kind: "Method", parameters: ["Color value"] },
        { name: "SetVisible", ret: "void", kind: "Method", parameters: ["bool visible"] },
        { name: "SetSuspended", ret: "void", kind: "Method", parameters: ["bool suspended"] },
        { name: "SetPermanent", ret: "void", kind: "Method", parameters: ["bool permanent"] },
        { name: "SetLifespan", ret: "void", kind: "Method", parameters: ["float seconds", "float fadepoint"] },
        { name: "SetAge", ret: "void", kind: "Method", parameters: ["float seconds"] },
        { name: "Dispose", ret: "void", kind: "Method", parameters: [] }
    ],
    LightningEffect: [
        { name: "Move", ret: "bool", kind: "Method", parameters: ["Vector3 start", "Vector3 end", "bool checkVisibility"] },
        { name: "SetColor", ret: "bool", kind: "Method", parameters: ["Color value"] },
        { name: "Dispose", ret: "void", kind: "Method", parameters: [] }
    ],
    UnitInventory: [
        { name: "BagSize", ret: "int", kind: "Method", parameters: [] },
        { name: "BagItem", ret: "item", kind: "Method", parameters: ["int slot"] },
        { name: "EquipmentItem", ret: "item", kind: "Method", parameters: ["loadoutslot slot"] },
        { name: "IsInBag", ret: "bool", kind: "Method", parameters: ["item value"] },
        { name: "IsEquipped", ret: "bool", kind: "Method", parameters: ["item value"] },
        { name: "HasAnyEquippedItem", ret: "bool", kind: "Method", parameters: [] },
        { name: "HasEquipmentType", ret: "bool", kind: "Method", parameters: ["equipmentType value"] },
        { name: "CanEquip", ret: "bool", kind: "Method", parameters: ["equipmentType value"] },
        { name: "HasEmptySlot", ret: "bool", kind: "Method", parameters: ["loadoutslot slot"] },
        { name: "Equip", ret: "bool", kind: "Method", parameters: ["item value"] },
        { name: "Unequip", ret: "void", kind: "Method", parameters: ["item value"] },
        { name: "UnequipSlot", ret: "item", kind: "Method", parameters: ["loadoutslot slot"] },
        { name: "ItemEquipmentType", ret: "equipmentType", kind: "Method", parameters: ["item value"] },
        { name: "ItemTag", ret: "itemTag", kind: "Method", parameters: ["item value"] }
    ],
    Talents: [
        { name: "Reset", ret: "void", kind: "Method", parameters: ["unit target"] },
        { name: "GrantAbility", ret: "bool", kind: "Method", parameters: ["unit target", "int abilityRawcode"] },
        { name: "RemoveAbility", ret: "bool", kind: "Method", parameters: ["unit target", "int abilityRawcode"] },
        { name: "AbilityRank", ret: "int", kind: "Method", parameters: ["unit target", "int abilityRawcode"] },
        { name: "SetAbilityRank", ret: "bool", kind: "Method", parameters: ["unit target", "int abilityRawcode", "int rank"] },
        { name: "SetAbilityPermanent", ret: "bool", kind: "Method", parameters: ["unit target", "int abilityRawcode", "bool permanent"] }
    ],
    RpgCombat: [
        { name: "Heal", ret: "float", kind: "Method", parameters: ["unit target", "unit source", "float amount", "bool isItem", "bool applyStatBonuses"] }
    ],
    UnitCombatStats: [
        { name: "Owner", ret: "unit", kind: "Method", parameters: [] },
        { name: "Strength", ret: "int", kind: "Method", parameters: ["bool includeBonuses"] },
        { name: "Agility", ret: "int", kind: "Method", parameters: ["bool includeBonuses"] },
        { name: "Intelligence", ret: "int", kind: "Method", parameters: ["bool includeBonuses"] },
        { name: "SetStrength", ret: "void", kind: "Method", parameters: ["int value", "bool permanent"] },
        { name: "SetAgility", ret: "void", kind: "Method", parameters: ["int value", "bool permanent"] },
        { name: "SetIntelligence", ret: "void", kind: "Method", parameters: ["int value", "bool permanent"] },
        { name: "Armor", ret: "float", kind: "Method", parameters: [] },
        { name: "SetArmor", ret: "void", kind: "Method", parameters: ["float value"] },
        { name: "BaseDamage", ret: "int", kind: "Method", parameters: ["int weaponIndex"] },
        { name: "SetBaseDamage", ret: "void", kind: "Method", parameters: ["int value", "int weaponIndex"] },
        { name: "DamageDiceNumber", ret: "int", kind: "Method", parameters: ["int weaponIndex"] },
        { name: "SetDamageDiceNumber", ret: "void", kind: "Method", parameters: ["int value", "int weaponIndex"] },
        { name: "DamageDiceSides", ret: "int", kind: "Method", parameters: ["int weaponIndex"] },
        { name: "SetDamageDiceSides", ret: "void", kind: "Method", parameters: ["int value", "int weaponIndex"] },
        { name: "AttackCooldown", ret: "float", kind: "Method", parameters: ["int weaponIndex"] },
        { name: "SetAttackCooldown", ret: "void", kind: "Method", parameters: ["float seconds", "int weaponIndex"] },
        { name: "MoveSpeed", ret: "float", kind: "Method", parameters: [] },
        { name: "SetMoveSpeed", ret: "void", kind: "Method", parameters: ["float value"] },
        { name: "MaxLife", ret: "int", kind: "Method", parameters: [] },
        { name: "SetMaxLife", ret: "void", kind: "Method", parameters: ["int value"] },
        { name: "MaxMana", ret: "int", kind: "Method", parameters: [] },
        { name: "SetMaxMana", ret: "void", kind: "Method", parameters: ["int value"] },
        { name: "Life", ret: "float", kind: "Method", parameters: [] },
        { name: "SetLife", ret: "void", kind: "Method", parameters: ["float value"] },
        { name: "Mana", ret: "float", kind: "Method", parameters: [] },
        { name: "SetMana", ret: "void", kind: "Method", parameters: ["float value"] },
        { name: "AbilityCooldown", ret: "float", kind: "Method", parameters: ["int abilityRawcode", "int level"] },
        { name: "AbilityCooldownRemaining", ret: "float", kind: "Method", parameters: ["int abilityRawcode"] },
        { name: "SetAbilityCooldownRemaining", ret: "void", kind: "Method", parameters: ["int abilityRawcode", "float seconds"] },
        { name: "AbilityCooldownPercent", ret: "float", kind: "Method", parameters: ["int abilityRawcode"] },
        { name: "SetAbilityCooldownPercent", ret: "void", kind: "Method", parameters: ["int abilityRawcode", "float percent"] },
        { name: "AdjustAbilityCooldownPercent", ret: "void", kind: "Method", parameters: ["int abilityRawcode", "float deltaPercent"] },
        { name: "AdjustAbilityCooldownRemaining", ret: "void", kind: "Method", parameters: ["int abilityRawcode", "float deltaSeconds"] },
        { name: "EndAbilityCooldown", ret: "void", kind: "Method", parameters: ["int abilityRawcode"] },
        { name: "StartAbilityCooldown", ret: "void", kind: "Method", parameters: ["int abilityRawcode", "float seconds"] }
    ],

    ItemSelection: [
        { name: "ChooseRandomRawcode", ret: "int", kind: "Method", parameters: ["itemtype type", "int level", "equipmentType equipment", "itemTag tag", "bool includeInvalidMorphs", "bool includeNonPickRandom"] }
    ],
    SpecialEffects: [
        { name: "Remove", ret: "void", kind: "Method", parameters: ["effect value"] }
    ],
    CameraSettings: [
        { name: "SetHotkeyTargetLockAllowed", ret: "void", kind: "Method", parameters: ["bool allowed"] },
        { name: "IsHotkeyTargetLockAllowed", ret: "bool", kind: "Method", parameters: [] }
    ],
    AudioSettings: [
        { name: "SetThematicMusicVolume", ret: "void", kind: "Method", parameters: ["int volume"] }
    ],
    InventoryEvents: [
        { name: "EquippedItem", ret: "item", kind: "Method", parameters: [] },
        { name: "UnequippedItem", ret: "item", kind: "Method", parameters: [] }
    ],
    Strings: [
        { name: "Length", ret: "int", kind: "Method", parameters: ["string value"] },
        { name: "Substring", ret: "string", kind: "Method", parameters: ["string value", "int startIndex", "int length"] },
        { name: "Replace", ret: "string", kind: "Method", parameters: ["string value", "string oldValue", "string newValue"] },
        { name: "IndexOf", ret: "int", kind: "Method", parameters: ["string value", "string searchValue"] },
        { name: "LastIndexOf", ret: "int", kind: "Method", parameters: ["string value", "string searchValue"] },
        { name: "Contains", ret: "bool", kind: "Method", parameters: ["string value", "string searchValue"] },
        { name: "Trim", ret: "string", kind: "Method", parameters: ["string value"] },
        { name: "TrimStart", ret: "string", kind: "Method", parameters: ["string value"] },
        { name: "TrimEnd", ret: "string", kind: "Method", parameters: ["string value"] },
        { name: "ToLower", ret: "string", kind: "Method", parameters: ["string value"] },
        { name: "ToUpper", ret: "string", kind: "Method", parameters: ["string value"] },
        { name: "Split", ret: "string[]", kind: "Method", parameters: ["string value", "string separator"] },
        { name: "Join", ret: "string", kind: "Method", parameters: ["string separator", "string[] values"] }
    ]
};

const DECLARATION_STOPWORDS = new Set(["namespace", "using", "readonly", "struct", "class", "enum", "const", "constexpr", "public", "private", "static", "new", "this", "if", "else", "do", "while", "for", "return", "break", "true", "false", "null", "var", "in", "is", "as", "get", "set"]);

function standardMembers(type: string) {
    const { name, args } = constructedType(type);
    const members = STANDARD_LIBRARY_MEMBERS[name] ?? [];
    if (args.length !== 1) return members;
    const specialize = (value: string) => specializeType(value, ["T"], args);
    return members.map(m => ({
        ...m, ret: specialize(m.ret), parameters: m.parameters.map(specialize)
    }));
}

const BUILTIN_TYPES = new Set((`
ability abilitybooleanfield abilitybooleanlevelarrayfield abilitybooleanlevelfield abilityintegerfield
abilityintegerlevelarrayfield abilityintegerlevelfield abilityrealfield abilityreallevelarrayfield
abilityreallevelfield abilitystringfield abilitystringlevelarrayfield abilitystringlevelfield agent aidifficulty equipmenttype equipmentType itemTag
alliancetype animtype armortype attacktype boolexpr buff button camerafield camerasetup code commandbuttoneffect
conditionfunc damagetype defeatcondition defensetype destructable dialog dialogevent effect effecttype event eventid
fgamestate filterfunc fogmodifier fogstate fogstyle force frameeventtype framehandle framepointtype gamecache
 gamedifficulty gameevent gamespeed gamestate gametype group handle hashtable heroattribute igamestate image integer
item itembooleanfield itemintegerfield itempool itemrealfield itemstringfield itemtag itemtype leaderboard lightning
limitop loadoutslot location mapcontrol mapdensity mapflag mapsetting mapvisibility metakeytype minimapicon
mousebuttontype movetype multiboard multiboarditem nothing originframetype oskeytype pathingflag pathingtype
placement player playercolor playergameresult playerevent playerscore playerslotstate playerstate playerunitevent
quest questitem race racepreference raritycontrol real rect regentype region sound soundtype startlocprio string
subanimtype targetflag terraindeformation texmapflags textaligntype texttag timerdialog timer trackable trigger
triggeraction triggercondition ubersplat unit unitbooleanfield unitcategory unitevent unitintegerfield unitpool
unitrealfield unitstate unitstringfield unittype unitweaponbooleanfield unitweaponintegerfield unitweaponrealfield
unitweaponstringfield version volumegroup weapontype weathereffect widget widgetevent
`).trim().split(/\s+/));

const nativeNames = new Set(NATIVES.map(n => n.name));
const constantNames = new Set(CONSTANTS);
const nativeByName = new Map(NATIVES.map(n => [n.name, n]));
const symbolCache = new Map<string, { expiresAt: number; value: SymbolsResult | null }>();
const symbolPending = new Map<string, Promise<SymbolsResult | null>>();

function compilerInvocation(args: string[]): { command: string; args: string[] } {
    const configured = vscode.workspace.getConfiguration("jasssharp").get<string>("compilerPath")?.trim().replace(/^"|"$/g, "") ?? "";
    const executable = configured || "jasssharp";
    if (executable.toLowerCase().endsWith(".dll"))
        return { command: "dotnet", args: [executable, ...args] };
    return { command: executable, args };
}

function projectDirectory(document: vscode.TextDocument): string {
    const file = document.uri.fsPath;
    const folder = vscode.workspace.getWorkspaceFolder(document.uri)?.uri.fsPath;
    const src = file.lastIndexOf(path.sep + "src" + path.sep);
    if (src > 0 && (!folder || src >= folder.length)) return file.slice(0, src);
    return folder ?? path.dirname(file);
}

// Query object metadata independently of source parsing. The initializer at the cursor
// is usually incomplete, and the document can contain other unfinished declarations.
const fieldRequests = new Map<string, Promise<FieldHint[]>>();

function fetchFields(document: vscode.TextDocument, kind: string, base: string): Promise<FieldHint[]> {
    if (!vscode.workspace.isTrusted || document.uri.scheme !== "file") return Promise.resolve([]);
    const root = projectDirectory(document);
    const config = vscode.workspace.getConfiguration("jasssharp", document.uri).get<string>("projectFile")?.trim() || "jasssharp.json";
    const invocation = compilerInvocation(["objects", "fields", root, kind, base, "--config", config]);
    const key = JSON.stringify(invocation);
    const pending = fieldRequests.get(key);
    if (pending) return pending;
    const request = new Promise<FieldHint[]>(resolve => {
        execFile(invocation.command, invocation.args, {
            cwd: root, encoding: "utf8", timeout: 3500, maxBuffer: 2 * 1024 * 1024, windowsHide: true
        }, (error, stdout) => {
            setTimeout(() => fieldRequests.delete(key), 1800);
            if (error) return resolve([]);
            try {
                const result = JSON.parse(stdout);
                resolve(Array.isArray(result) ? result : []);
            } catch { resolve([]); }
        });
    });
    fieldRequests.set(key, request);
    return request;
}

function fetchProjectSymbols(document: vscode.TextDocument): Promise<SymbolsResult | null> {
    if (document.uri.scheme !== "file") return Promise.resolve(null);

    const root = projectDirectory(document);
    const invocation = compilerInvocation(["symbols", document.uri.fsPath, "--project", root]);
    const cacheKey = `${invocation.command}\0${invocation.args.join("\0")}`;
    const cached = symbolCache.get(cacheKey);
    if (cached && cached.expiresAt > Date.now()) return Promise.resolve(cached.value);

    const pending = symbolPending.get(cacheKey);
    if (pending) return pending;

    const request = new Promise<SymbolsResult | null>(resolve => {
        execFile(invocation.command, invocation.args, {
            cwd: root,
            encoding: "utf8",
            timeout: 3500,
            maxBuffer: 2 * 1024 * 1024,
            windowsHide: true
        }, (error, stdout) => {
            let value: SymbolsResult | null = null;
            if (!error) {
                try {
                    const parsed = JSON.parse(stdout) as SymbolsResult;
                    if (parsed && typeof parsed === "object" && parsed.namespaces && Array.isArray(parsed.currentImports))
                        value = parsed;
                } catch {
                    value = null;
                }
            }

            const fallback = symbolCache.get(cacheKey)?.value ?? null;
            const result = value ?? fallback;
            symbolCache.set(cacheKey, { expiresAt: Date.now() + (value ? 1800 : 700), value: result });
            symbolPending.delete(cacheKey);
            resolve(result);
        });
    });

    symbolPending.set(cacheKey, request);
    return request;
}

function splitParameters(text: string): string[] {
    const result: string[] = [];
    let start = 0;
    let depth = 0;
    let inString = false;
    let escaped = false;

    for (let i = 0; i < text.length; i++) {
        const ch = text[i];
        if (inString) {
            if (escaped) escaped = false;
            else if (ch === "\\") escaped = true;
            else if (ch === '"') inString = false;
            continue;
        }
        if (ch === '"') { inString = true; continue; }
        if (ch === "<" || ch === "(") depth++;
        else if (ch === ">" || ch === ")") depth = Math.max(0, depth - 1);
        else if (ch === "," && depth === 0) {
            const part = text.slice(start, i).trim();
            if (part) result.push(part);
            start = i + 1;
        }
    }

    const last = text.slice(start).trim();
    if (last) result.push(last);
    return result;
}

function findMatchingBrace(text: string, openOffset: number): number {
    let depth = 0;
    let state: "normal" | "string" | "char" | "lineComment" | "blockComment" = "normal";
    let escaped = false;

    for (let i = openOffset; i < text.length; i++) {
        const ch = text[i];
        const next = text[i + 1];

        if (state === "lineComment") {
            if (ch === "\n") state = "normal";
            continue;
        }
        if (state === "blockComment") {
            if (ch === "*" && next === "/") { state = "normal"; i++; }
            continue;
        }
        if (state === "string" || state === "char") {
            if (escaped) escaped = false;
            else if (ch === "\\") escaped = true;
            else if ((state === "string" && ch === '"') || (state === "char" && ch === "'")) state = "normal";
            continue;
        }

        if (ch === "/" && next === "/") { state = "lineComment"; i++; continue; }
        if (ch === "/" && next === "*") { state = "blockComment"; i++; continue; }
        if (ch === '"') { state = "string"; continue; }
        if (ch === "'") { state = "char"; continue; }
        if (ch === "{") depth++;
        else if (ch === "}" && --depth === 0) return i;
    }

    return text.length;
}

function maskNonCode(text: string): string {
    const chars = text.split("");
    for (const token of tokenize(text)) {
        if (token.kind !== "comment" && token.kind !== "string") continue;
        for (let i = token.start; i < token.end; i++) {
            if (chars[i] !== "\n" && chars[i] !== "\r") chars[i] = " ";
        }
    }
    return chars.join("");
}

function readClasses(text: string, includeInterfaces = false): ClassInfo[] {
    const result: ClassInfo[] = [];
    const source = maskNonCode(text);
    const re = includeInterfaces ? /\b(?:class|struct|interface)\s+([A-Za-z_]\w*)[^;{]*\{/g : /\b(?:class|struct)\s+([A-Za-z_]\w*)[^;{]*\{/g;
    for (const match of source.matchAll(re)) {
        const open = (match.index ?? 0) + match[0].lastIndexOf("{");
        result.push({
            name: match[1],
            typeParameters: /<([\w,\s]+)>/.exec(match[0])?.[1].split(",").map(t => t.trim()) ?? [],
            start: match.index ?? 0,
            bodyStart: open + 1,
            bodyEnd: findMatchingBrace(text, open)
        });
    }
    return result;
}

function readFunctions(text: string, classes = readClasses(text)): FunctionInfo[] {
    const result: FunctionInfo[] = [];
    const source = maskNonCode(text);
    const re = /\b([A-Za-z_]\w*(?:\.\w+)*(?:<[\w.,<>\[\] \t]+>)?(?:\[\])*)\s+([A-Za-z_]\w*)\s*\(([^()]*)\)\s*(?=\{|;|=>)/g;

    for (const match of source.matchAll(re)) {
        const start = match.index ?? 0;
        const returnType = match[1];
        const name = match[2];
        if (DECLARATION_STOPWORDS.has(returnType) || name === "if" || name === "while" || name === "for" || name === "switch") continue;
        const nameOffset = start + match[0].lastIndexOf(name);
        const parameters = splitParameters(match[3]);
        const owner = classes.find(c => nameOffset >= c.bodyStart && nameOffset <= c.bodyEnd);
        const signatureEnd = start + match[0].length;
        const openingBrace = source.indexOf("{", signatureEnd);
        const hasBody = openingBrace >= 0 && source.slice(signatureEnd, openingBrace).trim() === "";
        result.push({
            name,
            returnType,
            parameters,
            signature: `${returnType} ${name}(${parameters.join(", ")})`,
            offset: nameOffset,
            isMethod: !!owner,
            bodyStart: hasBody ? openingBrace + 1 : undefined,
            bodyEnd: hasBody ? findMatchingBrace(text, openingBrace) : undefined
        });
    }

    return result;
}

function findInnermostBlockScope(
    text: string,
    fn: FunctionInfo,
    offset: number
): { start: number; end: number } {
    const bodyStart = fn.bodyStart!;
    const bodyEnd = fn.bodyEnd!;
    const source = maskNonCode(text.slice(bodyStart, bodyEnd));
    const stack: number[] = [];
    let best = { start: bodyStart, end: bodyEnd };

    for (let i = 0; i < source.length; i++) {
        const absolute = bodyStart + i;
        if (source[i] === "{") {
            stack.push(absolute);
            continue;
        }

        if (source[i] !== "}") continue;
        const open = stack.pop();
        if (open === undefined || offset <= open || offset >= absolute) continue;

        if (absolute - open < best.end - best.start) {
            best = { start: open + 1, end: absolute - 1 };
        }
    }

    const loopPattern = /\b(?:for|foreach)\s*\(/g;
    for (const match of source.matchAll(loopPattern)) {
        const loopStart = bodyStart + (match.index ?? 0);
        const openParen = loopStart + match[0].lastIndexOf("(");
        let depth = 0;
        let closeParen = -1;
        for (let i = openParen; i < source.length; i++) {
            if (source[i] === "(") depth++;
            else if (source[i] === ")" && --depth === 0) {
                closeParen = bodyStart + i;
                break;
            }
        }
        if (closeParen < 0 || offset < loopStart || offset > closeParen) continue;

        const blockOpen = source.indexOf("{", closeParen - bodyStart);
        if (blockOpen < 0) continue;
        const absoluteBlockOpen = bodyStart + blockOpen;
        const blockClose = findMatchingBrace(text, absoluteBlockOpen);
        if (blockClose < 0) continue;

        if (blockClose - loopStart < best.end - best.start)
            best = { start: loopStart, end: blockClose - 1 };
    }

    return best;
}

function readVariables(text: string, classes = readClasses(text), functions = readFunctions(text, classes)): VariableInfo[] {
    const result: VariableInfo[] = [];
    const source = maskNonCode(text);
    const classNames = new Set(classes.map(c => c.name));
    const typePattern = /\b([A-Za-z_]\w*(?:\.\w+)*(?:<[\w.,<>\[\] \t]+>)?(?:\[\])*)\s+([A-Za-z_]\w*)\s*(?==|;|,|\)|\bin\b)/g;

    for (const match of source.matchAll(typePattern)) {
        const type = match[1].replace(/\s+/g, "");
        const name = match[2];
        const offset = (match.index ?? 0) + match[0].lastIndexOf(name);
        if (DECLARATION_STOPWORDS.has(type) || name === "this" || name === "true" || name === "false") continue;
        const baseType = type.replace(/(?:\[\])+$/, "");
        if (!PRIMITIVE_TYPES.has(baseType.toLowerCase()) &&
            !(hasWarcraft3Using(text) && BUILTIN_TYPES.has(baseType.toLowerCase())) &&
            !classNames.has(baseType) && !/^[A-Z]/.test(baseType)) continue;
        result.push({ name, type, offset, isParameter: false });
    }

    const parameterVariables: VariableInfo[] = [];
    for (const fn of functions) {
        if (fn.bodyStart === undefined || fn.bodyEnd === undefined) continue;
        for (const parameter of fn.parameters) {
            const match = /^\s*(?:this\s+)?([A-Za-z_]\w*(?:\.\w+)*(?:<[\w.,<>\[\] \t]+>)?(?:\[\])*)\s+([A-Za-z_]\w*)/.exec(parameter);
            if (!match) continue;
            const fnText = text.slice(fn.offset);
            const paren = fnText.indexOf("(");
            const parameterTextOffset = fnText.slice(paren + 1).indexOf(parameter);
            if (paren < 0 || parameterTextOffset < 0) continue;
            const paramOffset = fn.offset + paren + 1 + parameterTextOffset + parameter.indexOf(match[2]);
            parameterVariables.push({
                name: match[2], type: match[1].replace(/\s+/g, ""), offset: paramOffset, isParameter: true,
                scopeStart: fn.bodyStart, scopeEnd: fn.bodyEnd
            });
        }
    }

    const parameterOffsets = new Set(parameterVariables.map(variable => variable.offset));
    for (let i = result.length - 1; i >= 0; i--) {
        if (parameterOffsets.has(result[i].offset)) result.splice(i, 1);
    }
    for (const variable of result) {
        if (parameterOffsets.has(variable.offset)) continue;
        const ownerFunction = functions.find(fn => fn.bodyStart !== undefined &&
            fn.bodyEnd !== undefined && variable.offset >= fn.bodyStart && variable.offset <= fn.bodyEnd);
        const ownerClass = classes.find(cls => variable.offset >= cls.bodyStart && variable.offset <= cls.bodyEnd);
        if (ownerFunction) {
            const scope = findInnermostBlockScope(text, ownerFunction, variable.offset);
            variable.scopeStart = scope.start;
            variable.scopeEnd = scope.end;
        } else if (ownerClass) {
            variable.scopeStart = ownerClass.bodyStart;
            variable.scopeEnd = ownerClass.bodyEnd;
        }
    }

    const varDeclarations = Array.from(source.matchAll(/\bvar\s+([A-Za-z_]\w*)\s*=\s*([^;\r\n]+)/g))
        .map(match => ({
            name: match[1],
            initializer: match[2].trim(),
            offset: (match.index ?? 0) + match[0].indexOf(match[1])
        }))
        .sort((a, b) => a.offset - b.offset);

    const priorDeclarations = [...result.filter(variable => !parameterOffsets.has(variable.offset)), ...parameterVariables]
        .sort((a, b) => a.offset - b.offset);

    const foreachVarPattern = /\bforeach\s*\(\s*var\s+([A-Za-z_]\w*)\s+in\s+([A-Za-z_]\w*(?:\s*\[[^\]]+\])*)\s*\)/g;
    for (const match of source.matchAll(foreachVarPattern)) {
        const name = match[1];
        const collectionExpression = match[2].trim();
        const offset = (match.index ?? 0) + match[0].indexOf(name);
        const ownerFunction = functions.find(fn => fn.bodyStart !== undefined &&
            fn.bodyEnd !== undefined && offset >= fn.bodyStart && offset <= fn.bodyEnd);
        if (!ownerFunction) continue;

        const collection = priorDeclarations
            .filter(variable => variable.name === (/^([A-Za-z_]\w*)/.exec(collectionExpression)?.[1] ?? "") && variable.offset < offset &&
                (variable.scopeStart === undefined || (variable.scopeStart <= offset && offset <= variable.scopeEnd!)))
            .sort((a, b) => b.offset - a.offset)[0];
        let collectionType: string | undefined = collection?.type;
        const collectionIndexCount = (collectionExpression.match(/\[/g) ?? []).length;
        for (let i = 0; i < collectionIndexCount && collectionType; i++) {
            if (collectionType.endsWith("[]")) collectionType = collectionType.slice(0, -2);
            else collectionType = undefined;
        }
        if (!collection) continue;

        let elementType: string | undefined;
        if (collectionType?.endsWith("[]")) elementType = collectionType.slice(0, -2);
        else if (collectionType?.startsWith("ObservableCollection<")) elementType = collectionType.slice("ObservableCollection<".length, -1);
        else if (collectionType === "group" && hasWarcraft3Using(text)) elementType = "unit";
        if (!elementType) continue;

        const scope = findInnermostBlockScope(text, ownerFunction, offset);
        const variable: VariableInfo = {
            name, type: elementType, offset, isParameter: false,
            scopeStart: scope.start, scopeEnd: scope.end
        };
        result.push(variable);
        priorDeclarations.push(variable);
        priorDeclarations.sort((a, b) => a.offset - b.offset);
    }

    for (const declaration of varDeclarations) {
        const ownerFunction = functions.find(fn => fn.bodyStart !== undefined &&
            fn.bodyEnd !== undefined && declaration.offset >= fn.bodyStart && declaration.offset <= fn.bodyEnd);
        const ownerClass = classes.find(cls => declaration.offset >= cls.bodyStart && declaration.offset <= cls.bodyEnd);
        const scope = ownerFunction
            ? findInnermostBlockScope(text, ownerFunction, declaration.offset)
            : ownerClass
                ? { start: ownerClass.bodyStart, end: ownerClass.bodyEnd }
                : undefined;
        const scopeStart = scope?.start;
        const scopeEnd = scope?.end;
        const visibleDeclarations = priorDeclarations.filter(prior => {
            if (prior.offset >= declaration.offset) return false;
            if (prior.scopeStart === undefined) return true;
            if (ownerFunction) {
                const priorFunction = functions.find(fn => fn.bodyStart !== undefined &&
                    fn.bodyEnd !== undefined && prior.offset >= fn.bodyStart && prior.offset <= fn.bodyEnd);
                return priorFunction === ownerFunction &&
                    prior.scopeStart <= declaration.offset && declaration.offset <= prior.scopeEnd!;
            }
            return !!ownerClass && prior.scopeStart <= declaration.offset &&
                declaration.offset <= prior.scopeEnd! &&
                prior.offset >= ownerClass.bodyStart && prior.offset <= ownerClass.bodyEnd;
        });
        const knownTypes = new Map<string, string>();
        for (const prior of visibleDeclarations) knownTypes.set(prior.name, prior.type);

        const initializer = declaration.initializer;
        let inferred: string | undefined;
        const creation = createdType(initializer);
        if (creation) inferred = creation;
        else if (/^(?:true|false)$/.test(initializer)) inferred = "bool";
        else if (/^null$/.test(initializer)) inferred = undefined;
        else if (/^["']/.test(initializer)) inferred = "string";
        else if (/^\d+(?:\.\d+)?(?:[eE][+-]?\d+)?$/.test(initializer))
            inferred = /[.eE]/.test(initializer) ? "float" : "int";
        else {
            const indexed = /^([A-Za-z_]\w*)((?:\s*\[[^\]]+\])+)$/.exec(initializer);
            if (indexed) {
                inferred = knownTypes.get(indexed[1]);
                const indexCount = (indexed[2].match(/\[/g) ?? []).length;
                for (let i = 0; i < indexCount && inferred; i++) {
                    if (inferred === "string") continue;
                    if (inferred.startsWith("ObservableCollection<")) inferred = inferred.slice("ObservableCollection<".length, -1);
                    else if (inferred.endsWith("[]")) inferred = inferred.slice(0, -2);
                    else inferred = undefined;
                }
            }

            const identifier = /^([A-Za-z_]\w*)$/.exec(initializer);
            if (identifier) inferred = knownTypes.get(identifier[1]);

            if (!inferred) {
                const access = /^([A-Za-z_]\w*)\.([A-Za-z_]\w*)(?:\([^()]*\))?$/.exec(initializer);
                const receiver = access && knownTypes.get(access[1]);
                if (access && receiver) {
                    inferred = customMembersFor(text, receiver).find(m => m.name === access[2])?.type ??
                        standardMembers(receiver).find(m => m.name === access[2])?.ret;
                }
            }

            if (!inferred) {
                const call = /^([A-Za-z_]\w*)\s*\(/.exec(initializer);
                if (call) inferred = functions.find(fn => fn.name === call[1])?.returnType ?? nativeReturnType(call[1], text);
            }

            if (!inferred && /[+*/%-]/.test(initializer)) {
                const operands = initializer.split(/[+*/%-]/).map(part => part.trim()).filter(Boolean);
                const operandTypes = operands.map(part => {
                    if (/^\d+(?:\.\d+)?(?:[eE][+-]?\d+)?$/.test(part))
                        return /[.eE]/.test(part) ? "float" : "int";
                    return knownTypes.get(part);
                });
                if (operandTypes.length && operandTypes.every(Boolean) && operandTypes.some(type => type === "float"))
                    inferred = "float";
                else if (operandTypes.length && operandTypes.every(type => type === "int"))
                    inferred = "int";
            }
        }

        if (inferred) {
            const inferredVariable: VariableInfo = {
                name: declaration.name, type: inferred, offset: declaration.offset, isParameter: false,
                scopeStart, scopeEnd
            };
            result.push(inferredVariable);
            priorDeclarations.push(inferredVariable);
            priorDeclarations.sort((a, b) => a.offset - b.offset);
        }
    }

    result.push(...parameterVariables);

    // The latest declaration wins for a variable name in a simple lexical scan.
    result.sort((a, b) => a.offset - b.offset);
    return result;
}

function readClassMembers(text: string, classInfo: ClassInfo): Array<{ name: string; type: string; kind: "Method" | "Property" | "Event"; parameters: string[] }> {
    const body = maskNonCode(text.slice(classInfo.bodyStart, classInfo.bodyEnd));
    const depthAt = new Int32Array(body.length);
    let depth = 0;
    for (let i = 0; i < body.length; i++) {
        depthAt[i] = depth;
        if (body[i] === "{") depth++;
        else if (body[i] === "}") depth = Math.max(0, depth - 1);
    }

    const result: Array<{ name: string; type: string; kind: "Method" | "Property" | "Event"; parameters: string[] }> = [];
    const events = /\bevent\s+([A-Za-z_]\w*(?:\.\w+)*(?:<[\w.,<>\[\] ]+>)?)\s+([A-Za-z_]\w*)\s*;/g;
    for (const match of body.matchAll(events)) {
        if (depthAt[match.index ?? 0] === 0)
            result.push({ name: match[2], type: match[1], kind: "Event", parameters: [] });
    }
    const properties = /\b([A-Za-z_]\w*(?:\.\w+)*(?:<[\w.,<>\[\] ]+>)?(?:\[\])*)\s+([A-Za-z_]\w*)\s*(?=\{|=>)/g;
    for (const match of body.matchAll(properties)) {
        if (depthAt[match.index ?? 0] === 0)
            result.push({ name: match[2], type: match[1], kind: "Property", parameters: [] });
    }
    const destructor = /~([A-Za-z_]\w*)\s*\(\s*\)/g;
    for (const match of body.matchAll(destructor)) {
        const matchOffset = match.index ?? 0;
        if (depthAt[matchOffset] === 0 && match[1] === classInfo.name) {
            result.push({ name: "Dispose", type: "void", kind: "Method", parameters: [] });
        }
    }
    const re = /\b(?:public\s+|private\s+|static\s+|const\s+|constexpr\s+)*([A-Za-z_]\w*(?:\.\w+)*(?:<[\w.,<>\[\] \t]+>)?(?:\[\])*)\s+([A-Za-z_]\w*)\s*(\(([^()]*)\))?/g;
    for (const match of body.matchAll(re)) {
        const matchOffset = match.index ?? 0;
        if (depthAt[matchOffset] !== 0 || DECLARATION_STOPWORDS.has(match[1])) continue;
        if (match[1] === "event" && !match[3] && !body.slice(matchOffset + match[0].length).trimStart().startsWith(";")) continue;
        result.push({
            name: match[2],
            type: match[1],
            kind: match[3] ? "Method" : "Property",
            parameters: match[4] ? splitParameters(match[4]) : []
        });
    }
    return result;
}

function customMembersFor(text: string, type: string) {
    const { name, args } = constructedType(type);
    const info = readClasses(text, true).find(c => c.name === name);
    const structure = text.includes("struct") ? indexSource("", text)?.root.children
        .find(node => node.kind === "struct" && node.name === name) : undefined;
    const components = structure?.children.filter(p => p.positional)
        .map(p => ({ name: p.name, type: p.detail, kind: "Property" as const, parameters: [] as string[] })) ?? [];
    if (!info) return components;
    const bind = (value: string) => specializeType(value, info.typeParameters, args);
    return [...components, ...readClassMembers(text, info).map(member => ({
        ...member, type: bind(member.type), parameters: member.parameters.map(bind)
    }))];
}

function getCurrentClass(text: string, offset: number): ClassInfo | undefined {
    return readClasses(text).filter(c => c.start < offset && offset <= c.bodyEnd).sort((a, b) => b.start - a.start)[0];
}

function isVariableVisibleAt(
    variable: VariableInfo,
    offset: number,
    currentFunction: FunctionInfo | undefined,
    currentClass: ClassInfo | undefined
): boolean {
    if (variable.offset >= offset) return false;
    if (variable.scopeStart === undefined) return true;
    if (currentFunction && variable.offset >= currentFunction.bodyStart! &&
        variable.offset <= currentFunction.bodyEnd! &&
        variable.scopeStart >= currentFunction.bodyStart! &&
        variable.scopeEnd! <= currentFunction.bodyEnd! &&
        variable.scopeStart <= offset && variable.scopeEnd !== undefined && offset <= variable.scopeEnd) return true;
    return !!currentClass && variable.scopeStart === currentClass.bodyStart &&
        variable.scopeEnd === currentClass.bodyEnd;
}

function visibleVariables(text: string, offset: number): VariableInfo[] {
    const classes = readClasses(text);
    const functions = readFunctions(text, classes);
    const currentFunction = functions
        .filter(fn => fn.bodyStart !== undefined && fn.bodyEnd !== undefined &&
            fn.bodyStart <= offset && offset <= fn.bodyEnd)
        .sort((a, b) => b.offset - a.offset)[0];
    const currentClass = classes
        .filter(cls => cls.bodyStart <= offset && offset <= cls.bodyEnd)
        .sort((a, b) => b.start - a.start)[0];

    return readVariables(text, classes, functions).filter(variable =>
        isVariableVisibleAt(variable, offset, currentFunction, currentClass));
}

function latestVariableType(name: string, text: string, offset: number): string | undefined {
    const variables = visibleVariables(text, offset).filter(variable => variable.name === name);
    return variables.length ? variables[variables.length - 1].type : undefined;
}

function inferExpressionType(expression: string, documentText: string, offset: number): string | undefined {
    const expr = expression.trim().replace(/^\(+|\)+$/g, "");
    if (!expr) return undefined;
    if (expr === "this") return getCurrentClass(documentText, offset)?.name;
    const creation = createdType(expr);
    if (creation) return creation;
    if (/^\d+\.\d/.test(expr)) return "float";
    if (/^\d/.test(expr)) return "int";
    if (/^"/.test(expr)) return "string";
    if (/^(true|false)$/.test(expr)) return "bool";

    const indexedExpression = /^([A-Za-z_]\w*)((?:\s*\[[^\]]+\])+)$/.exec(expr);
    if (indexedExpression) {
        let indexedType = latestVariableType(indexedExpression[1], documentText, offset);
        const indexCount = (indexedExpression[2].match(/\[/g) ?? []).length;
        for (let i = 0; i < indexCount && indexedType; i++) {
            if (indexedType === "string") continue;
            if (indexedType.startsWith("ObservableCollection<")) indexedType = indexedType.slice("ObservableCollection<".length, -1);
            else if (indexedType.endsWith("[]")) indexedType = indexedType.slice(0, -2);
            else return undefined;
        }
        return indexedType;
    }

    const segments = expr.split(".");
    let type = latestVariableType(segments[0], documentText, offset);
    if (!type && ((hasWarcraft3Using(documentText) && BUILTIN_TYPES.has(segments[0].toLowerCase())) ||
        readClasses(documentText).some(c => c.name === segments[0]) || Object.prototype.hasOwnProperty.call(STANDARD_LIBRARY_MEMBERS, segments[0])))
        type = segments[0];
    if (!type && segments[0] === "this") type = getCurrentClass(documentText, offset)?.name;
    if (!type) {
        const callName = /^([A-Za-z_]\w*)\s*\(/.exec(segments[0])?.[1];
        if (callName) type = readFunctions(documentText).find(f => f.name === callName)?.returnType ?? nativeReturnType(callName, documentText);
    }

    for (let i = 1; i < segments.length && type; i++) {
        const memberName = segments[i].replace(/\(.*$/, "");
        const nativeMember = hasWarcraft3Using(documentText)
            ? MEMBERS.find(m => m.type === type && m.name === memberName)
            : undefined;
        if (nativeMember) {
            type = nativeMember.ret;
            continue;
        }
        const custom = customMembersFor(documentText, type).find(m => m.name === memberName);
        type = custom?.type ?? standardMembers(type).find(m => m.name === memberName)?.ret;
    }
    return type;
}

function collectLiveAssignmentDiagnostics(document: vscode.TextDocument): vscode.Diagnostic[] {
    const text = document.getText();
    const source = maskNonCode(text);
    const classes = readClasses(text);
    const functions = readFunctions(text, classes);
    const variables = readVariables(text, classes, functions);
    const diagnostics: vscode.Diagnostic[] = [];
    const assignmentPattern = /\b([A-Za-z_]\w*(?:\s*\[[^\]]+\])*)\s*(\+=|-=|\*=|\/=|%=|(?<![=!<>])=(?![=>=]))\s*([^;\r\n{}]+)/g;

    for (const match of source.matchAll(assignmentPattern)) {
        const targetExpression = match[1].trim();
        const targetName = /^([A-Za-z_]\w*)/.exec(targetExpression)?.[1];
        if (!targetName) continue;

        const operator = match[2];
        const expression = match[3].trim();
        const targetOffset = (match.index ?? 0) + match[0].indexOf(targetName);
        const target = variables
            .filter(variable => variable.name === targetName && variable.offset < targetOffset &&
                (variable.scopeStart === undefined || (variable.scopeStart <= targetOffset && targetOffset <= variable.scopeEnd!)))
            .sort((a, b) => b.offset - a.offset)[0];

        if (!target) continue;
        if (variables.some(variable => variable.offset === targetOffset)) continue;

        let expectedType: string | undefined = target.type;
        const indexCount = (targetExpression.match(/\[/g) ?? []).length;
        for (let i = 0; i < indexCount && expectedType; i++) {
            if (expectedType === "string") continue;
            if (expectedType.startsWith("ObservableCollection<")) expectedType = expectedType.slice("ObservableCollection<".length, -1);
            else if (expectedType.endsWith("[]")) expectedType = expectedType.slice(0, -2);
            else expectedType = undefined;
        }
        if (!expectedType) continue;

        const expressionOffset = (match.index ?? 0) + match[0].indexOf(match[3]);
        const actualType = inferExpressionType(expression, text, expressionOffset);
        if (!actualType || actualType === "null") continue;

        let incompatible = false;
        if (operator === "=") {
            incompatible = !areEditorTypesCompatible(actualType, expectedType);
        } else if (expectedType === "int" || expectedType === "float") {
            incompatible = !["int", "float"].includes(actualType) ||
                (expectedType === "int" && actualType === "float");
        } else if (expectedType === "string" && operator === "+=") {
            incompatible = actualType !== "string";
        } else if (expectedType === "bool" || expectedType === "string") {
            incompatible = true;
        }

        if (!incompatible) continue;
        const startPosition = document.positionAt(expressionOffset);
        const endPosition = document.positionAt(Math.min(text.length, expressionOffset + Math.max(1, match[3].trim().length)));
        const diagnostic = new vscode.Diagnostic(
            new vscode.Range(startPosition, endPosition),
            `Несовместимое присваивание: выражение типа ${actualType} нельзя присвоить ${targetExpression} типа ${expectedType}`,
            vscode.DiagnosticSeverity.Error
        );
        diagnostic.source = "JASS#";
        diagnostic.code = "JASS001";
        diagnostics.push(diagnostic);
    }

    return diagnostics;
}

function areEditorTypesCompatible(actual: string, expected: string): boolean {
    if (actual.replace(/\s+/g, "") === expected.replace(/\s+/g, "") || actual === "null") return true;
    return expected === "float" && actual === "int";
}

function hasWarcraft3Using(text: string): boolean {
    return /\busing\s+Warcraft3\s*;?/i.test(text);
}

function nativeReturnType(name: string, sourceText?: string): string | undefined {
    if (sourceText !== undefined && !hasWarcraft3Using(sourceText)) return undefined;
    const native = nativeByName.get(name);
    if (!native) return undefined;
    const arrow = /→\s*([A-Za-z_]\w*)/.exec(native.sig);
    return arrow?.[1];
}

function signatureFromNative(name: string): string | undefined {
    const native = nativeByName.get(name);
    if (!native) return undefined;
    return native.sig;
}

function signatureFromFunction(fn: FunctionInfo): string {
    return fn.signature;
}

function addCompletion(items: vscode.CompletionItem[], seen: Set<string>, name: string, kind: vscode.CompletionItemKind,
    detail: string, range: vscode.Range, sortPrefix: string, insertText?: vscode.SnippetString, documentation?: string): void {
    if (seen.has(name)) return;
    seen.add(name);
    const item = new vscode.CompletionItem(name, kind);
    item.range = range;
    item.detail = detail;
    item.sortText = `${sortPrefix}_${name}`;
    item.filterText = name;
    if (insertText) item.insertText = insertText;
    if (documentation) item.documentation = new vscode.MarkdownString(documentation);
    items.push(item);
}

function isInsideCommentOrString(text: string, offset: number): boolean {
    let state: "normal" | "string" | "char" | "lineComment" | "blockComment" = "normal";
    let escaped = false;
    for (let i = 0; i < offset && i < text.length; i++) {
        const ch = text[i], next = text[i + 1];
        if (state === "lineComment") { if (ch === "\n") state = "normal"; continue; }
        if (state === "blockComment") { if (ch === "*" && next === "/") { state = "normal"; i++; } continue; }
        if (state === "string" || state === "char") {
            if (escaped) escaped = false;
            else if (ch === "\\") escaped = true;
            else if ((state === "string" && ch === '"') || (state === "char" && ch === "'")) state = "normal";
            continue;
        }
        if (ch === "/" && next === "/") { state = "lineComment"; i++; }
        else if (ch === "/" && next === "*") { state = "blockComment"; i++; }
        else if (ch === '"') state = "string";
        else if (ch === "'") state = "char";
    }
    return state !== "normal";
}

function parameterNames(parameters: string[]): string[] {
    return parameters.map((p, index) => {
        const match = /([A-Za-z_]\w*)\s*$/.exec(p);
        return match?.[1] ?? `arg${index + 1}`;
    });
}

function parseOpenCall(text: string, offset: number): { name: string; owner?: string; creation?: string; argumentIndex: number; start: number } | undefined {
    const stack: Array<{ start: number; commas: number; depth: number }> = [];
    let depth = 0;
    let state: "normal" | "string" | "char" | "lineComment" | "blockComment" = "normal";
    let escaped = false;

    for (let i = 0; i < offset; i++) {
        const ch = text[i], next = text[i + 1];
        if (state === "lineComment") { if (ch === "\n") state = "normal"; continue; }
        if (state === "blockComment") { if (ch === "*" && next === "/") { state = "normal"; i++; } continue; }
        if (state === "string" || state === "char") {
            if (escaped) escaped = false;
            else if (ch === "\\") escaped = true;
            else if ((state === "string" && ch === '"') || (state === "char" && ch === "'")) state = "normal";
            continue;
        }
        if (ch === "/" && next === "/") { state = "lineComment"; i++; continue; }
        if (ch === "/" && next === "*") { state = "blockComment"; i++; continue; }
        if (ch === '"') { state = "string"; continue; }
        if (ch === "'") { state = "char"; continue; }
        if (ch === "(") stack.push({ start: i, commas: 0, depth });
        else if (ch === ")") stack.pop();
        else if (ch === "{" || ch === "[") depth++;
        else if (ch === "}" || ch === "]") depth--;
        else if (ch === "," && stack.length && stack[stack.length - 1].depth === depth)
            stack[stack.length - 1].commas++;
    }

    const open = stack[stack.length - 1];
    if (!open) return undefined;
    const before = text.slice(0, open.start).trimEnd();
    const creation = /\bnew\s+([A-Za-z_]\w*(?:\.\w+)*(?:<[\w.\[\],<>\s]+>)?)$/.exec(before)?.[1];
    if (creation) return { name: constructedType(creation).name, creation, start: open.start, argumentIndex: open.commas };
    const numeric = /(\d+(?:\.\d+)?)\.([A-Za-z_]\w*)$/.exec(before);
    if (numeric && !/\w/.test(before[numeric.index - 1] ?? ""))
        return { owner: numeric[1], name: numeric[2], start: open.start, argumentIndex: open.commas };
    const match = /([A-Za-z_]\w*(?:\.[A-Za-z_]\w*)*)$/.exec(before);
    if (!match) return undefined;
    const segments = match[1].split(".");
    return {
        name: segments[segments.length - 1],
        owner: segments.length > 1 ? segments[segments.length - 2] : undefined,
        start: open.start,
        argumentIndex: open.commas
    };
}

function buildFunctionSignatures(document: vscode.TextDocument): Map<string, FunctionInfo> {
    const classes = readClasses(document.getText());
    return new Map(readFunctions(document.getText(), classes).map(f => [f.name, f]));
}

export function registerLanguageFeatures(context: vscode.ExtensionContext, symbols: ProjectIndex): void {
    // A standalone tsc/watch build can run before npm's catalog generation step.
    const catalog = path.join(__dirname, "extensionMethods.json");
    const library: ExtensionSignature[] = existsSync(catalog) ? require(catalog) : [];
    const modulesPath = path.join(__dirname, "modules.json");
    const modules: ModuleInfo[] = existsSync(modulesPath) ? require(modulesPath) : [{ name: "Warcraft3", symbols: [] }];
    async function extensions(document: vscode.TextDocument, type: string) {
        const source = await symbols.read(document.uri);
        if (!source) return [];
        const project = await symbols.extensions(document.uri);
        return visibleExtensions(source, type, [...project, ...library]);
    }

    async function chainedType(document: vscode.TextDocument, text: string, offset: number,
        chain: NonNullable<ReturnType<typeof extensionChain>>) {
        let type = inferExpressionType(chain.receiver, text, offset);
        for (const name of chain.methods) {
            if (!type) return undefined;
            const own: string | undefined = customMembersFor(text, type).find(m => m.name === name && m.kind === "Method")?.type ??
                standardMembers(type).find(m => m.name === name && m.kind === "Method")?.ret;
            if (own) { type = own; continue; }
            const methods = await extensions(document, type);
            const returns = new Set(methods.filter(m => m.name === name).map(m => m.ret));
            if (returns.size !== 1) return undefined;
            type = [...returns][0];
        }
        return type;
    }

    const liveDiagnostics = vscode.languages.createDiagnosticCollection("jasssharp-live-types");
    context.subscriptions.push(liveDiagnostics);
    const refreshLiveDiagnostics = (document: vscode.TextDocument): void => {
        if (document.languageId !== "jasssharp" || document.uri.scheme !== "file") return;
        liveDiagnostics.set(document.uri, collectLiveAssignmentDiagnostics(document));
    };
    context.subscriptions.push(
        vscode.workspace.onDidOpenTextDocument(refreshLiveDiagnostics),
        vscode.workspace.onDidChangeTextDocument(event => refreshLiveDiagnostics(event.document)),
        vscode.workspace.onDidCloseTextDocument(document => liveDiagnostics.delete(document.uri)),
        vscode.workspace.onDidSaveTextDocument(refreshLiveDiagnostics)
    );
    for (const document of vscode.workspace.textDocuments) refreshLiveDiagnostics(document);

    // Resolve only the selected suggestion, even for large native catalogs.
    const contexts = new WeakMap<vscode.CompletionItem, {
        document: vscode.TextDocument; version: number; offset: number; receiver?: string;
    }>();
    function documented(items: vscode.CompletionItem[], document: vscode.TextDocument, offset: number, receiver?: string) {
        const context = { document, version: document.version, offset, receiver };
        for (const item of items) {
            if (!item.documentation && item.kind !== vscode.CompletionItemKind.Keyword) contexts.set(item, context);
        }
        return items;
    }

    const completionProvider: vscode.CompletionItemProvider = {
        async resolveCompletionItem(item, token) {
            const entry = contexts.get(item);
            if (!entry || typeof item.label !== "string") return item;
            const { document, version, offset, receiver } = entry;
            if (version !== document.version) return item;
            const source = await symbols.read(document.uri);
            if (!source || token.isCancellationRequested) return item;
            const refs = await symbols.references(document.uri);
            if (version === document.version && !token.isCancellationRequested)
                item.documentation = refs.completion(source, offset, item.label, receiver)?.documentation?.text;
            return item;
        },
        async provideCompletionItems(document, position, _token, _context) {
            const beforeCursor = document.lineAt(position.line).text.slice(0, position.character);
            const space = _context.triggerCharacter === " ";
            if (space && !/(?:\busing|[,{])[ \t]+$/.test(beforeCursor)) return [];
            const fullText = document.getText();
            const offset = document.offsetAt(position);
            if (isInsideCommentOrString(fullText, offset)) return [];

            const directive = usingContext(fullText, offset);
            if (directive) {
                const snapshot = await symbols.project(document.uri);
                if (_token.isCancellationRequested) return [];
                const pathRange = new vscode.Range(document.positionAt(directive.start), document.positionAt(directive.end));
                return moduleCompletions(directive, moduleCatalog(snapshot.sources), modules).map(entry => {
                    const item = new vscode.CompletionItem(entry.name, vscode.CompletionItemKind.Module);
                    item.range = pathRange;
                    item.filterText = entry.name;
                    item.sortText = (entry.project ? "00_" : "01_") + entry.name;
                    item.detail = entry.project ? "Project module" : entry.name === "Warcraft3" ? "Warcraft III API" : "JASS# standard library";
                    if (entry.symbols.length) item.documentation = entry.symbols.join(", ");
                    item.insertText = entry.name + directive.semicolon;
                    return item;
                });
            }

            const range = document.getWordRangeAtPosition(position) ?? new vscode.Range(position, position);
            if (/(?:^|[,{])\s*\w*$/.test(beforeCursor) && fullText.includes("new")) {
                const source = await symbols.read(document.uri);
                const init = source && initializerContext(source, offset);
                if (source && init) {
                    const { types } = await symbols.project(document.uri);
                    if (_token.isCancellationRequested) return [];
                    const suffix = /^\s*=/.test(fullText.slice(document.offsetAt(range.end))) ? "" : " = ";
                    return initializerMembers(source, types, init).map(field => {
                        const kind = field.kind === "property" ? vscode.CompletionItemKind.Property : vscode.CompletionItemKind.Field;
                        const item = new vscode.CompletionItem(field.name, kind);
                        item.detail = field.detail;
                        item.documentation = field.documentation?.text;
                        item.range = range;
                        item.insertText = field.name + suffix;
                        return item;
                    });
                }
            }
            if (space) return [];
            const dotMatch = /([A-Za-z_]\w*(?:\.[A-Za-z_]\w*)*|\d+(?:\.\d+)?)\.([A-Za-z_]\w*)?$/.exec(beforeCursor);
            const items: vscode.CompletionItem[] = [];
            const seen = new Set<string>();

            const hasObjectData = /\busing\s+Warcraft3\.ObjectData\b/.test(maskNonCode(fullText));
            const chain = extensionChain(beforeCursor);
            if (dotMatch || chain) {
                const receiver = chain?.receiver ?? dotMatch![1];
                const receiverType = chain ? await chainedType(document, fullText, offset, chain) :
                    inferExpressionType(receiver, fullText, offset);
                if (receiver === "ObjectData" && hasObjectData) {
                    for (const kind of objectKinds)
                        addCompletion(items, seen, kind, vscode.CompletionItemKind.Method,
                            kind + "(baseId, id, fields...) : int", range, "00",
                            new vscode.SnippetString(kind + "('${1:base}', '${2:new1}'$0)"));
                    return items;
                }
                if (!receiverType) {
                    const symbols = await fetchProjectSymbols(document);
                    const ns = symbols && importedNamespace(receiver, symbols.currentImports);
                    if (symbols && ns) {
                        for (const entry of symbols.namespaces[ns]?.rawcodes ?? [])
                            addCompletion(items, seen, entry.name, vscode.CompletionItemKind.Constant,
                                describeRawcode(receiver, entry), range, "00");
                    }
                    return items;
                }

                const custom = customMembersFor(fullText, receiverType);
                const standard = standardMembers(receiverType);
                if (hasWarcraft3Using(fullText) && HANDLE_TYPES.has(receiverType.toLowerCase())) {
                    addCompletion(items, seen, "HandleId", vscode.CompletionItemKind.Property,
                        `${receiverType}.HandleId : int (GetHandleId)`, range, "00");
                }
                for (const member of [...(hasWarcraft3Using(fullText) ? MEMBERS : []).filter(m => m.type === receiverType), ...standard]) {
                    const isMethod = member.kind === "Method";
                    addCompletion(items, seen, member.name,
                        isMethod ? vscode.CompletionItemKind.Method : member.kind === "Event" ? vscode.CompletionItemKind.Event : vscode.CompletionItemKind.Property,
                        `${receiverType}.${member.name} : ${member.ret}${isMethod ? " (method)" : ""}`,
                        range, "00", isMethod ? new vscode.SnippetString(`${member.name}($0)`) : undefined);
                }
                for (const member of custom) {
                    const isMethod = member.kind === "Method";
                    addCompletion(items, seen, member.name,
                        isMethod ? vscode.CompletionItemKind.Method : member.kind === "Event" ? vscode.CompletionItemKind.Event : vscode.CompletionItemKind.Property,
                        `${member.name} : ${member.type}${isMethod ? " (method)" : ""}`,
                        range, "01", isMethod ? new vscode.SnippetString(`${member.name}($0)`) : undefined);
                }
                for (const method of await extensions(document, receiverType)) {
                    if (_token.isCancellationRequested) return [];
                    if (seen.has(method.name)) continue;
                    addCompletion(items, seen, method.name, vscode.CompletionItemKind.Method,
                        method.owner + "." + method.name + "(" + method.parameters.join(", ") + ") : " + method.ret + " (extension)",
                        range, "02", new vscode.SnippetString(method.name + "($0)"));
                    items[items.length - 1].documentation = method.documentation?.text;
                }
                return documented(items, document, offset, receiverType);
            }

            if (hasObjectData) {
                addCompletion(items, seen, "ObjectData", vscode.CompletionItemKind.Module, "Warcraft3.ObjectData", range, "01");
                const outer = parseOpenCall(fullText, offset);
                if (outer?.owner === "ObjectData" && objectKinds.includes(outer.name)) {
                    const base = /^\s*'([a-zA-Z0-9_]{4})'\s*,/.exec(fullText.slice(outer.start + 1, offset));
                    if (base && outer.argumentIndex >= 2) {
                        const hints = await fetchFields(document, outer.name, base[1]);
                        if (_token.isCancellationRequested) return [];
                        for (const hint of hints) {
                            const snippet = fieldSnippet(hint);
                            if (!snippet) continue;
                            const label = hint.name ? hint.id + " · " + hint.name : hint.id;
                            addCompletion(items, seen, label, vscode.CompletionItemKind.Field,
                                outer.name + " · " + hint.storage + " · " + base[1], range, "01",
                                new vscode.SnippetString(snippet));
                        }
                    }
                    for (const [field, parameters] of Object.entries(objectFieldsFor(outer.name))) {
                        addCompletion(items, seen, field, vscode.CompletionItemKind.Function,
                            field + "(" + parameters.join(", ") + ")", range, "00",
                            new vscode.SnippetString(field + "($0)"));
                    }
                }
            }

            const classes = readClasses(fullText);
            const functions = readFunctions(fullText, classes);
            const variables = visibleVariables(fullText, offset);
            for (const fn of functions) {
                const info = `${fn.signature} : ${fn.returnType}`;
                addCompletion(items, seen, fn.name,
                    fn.isMethod ? vscode.CompletionItemKind.Method : vscode.CompletionItemKind.Function,
                    info, range, "00", new vscode.SnippetString(`${fn.name}($0)`));
            }

            const projectSymbols = await fetchProjectSymbols(document);
            if (projectSymbols) {
                for (const namespace of projectSymbols.currentImports) {
                    const ns = projectSymbols.namespaces[namespace];
                    if (!ns) continue;
                    for (const name of ns.classes)
                        addCompletion(items, seen, name, vscode.CompletionItemKind.Class, `${namespace} class`, range, "02");
                    for (const name of ns.interfaces)
                        addCompletion(items, seen, name, vscode.CompletionItemKind.Interface, `${namespace} interface`, range, "02");
                    for (const name of ns.functions)
                        addCompletion(items, seen, name, vscode.CompletionItemKind.Function, `${namespace} function`, range, "02", new vscode.SnippetString(`${name}($0)`));
                    for (const entry of ns.rawcodes ?? [])
                        addCompletion(items, seen, entry.name, vscode.CompletionItemKind.Constant,
                            describeRawcode(namespace, entry), range, "02");
                    for (const name of ns.consts)
                        addCompletion(items, seen, name, vscode.CompletionItemKind.Constant, `${namespace} const`, range, "02");
                    for (const name of ns.fields)
                        addCompletion(items, seen, name, vscode.CompletionItemKind.Field, `${namespace} field`, range, "03");
                }
            }

            for (const variable of variables.slice().reverse()) {
                addCompletion(items, seen, variable.name, vscode.CompletionItemKind.Variable,
                    `${variable.type} ${variable.name}${variable.isParameter ? " (parameter)" : ""}`,
                    range, "00");
            }
            for (const cls of classes)
                addCompletion(items, seen, cls.name, vscode.CompletionItemKind.Class, "JASS# class", range, "01");

            if (hasWarcraft3Using(fullText)) {
                for (const native of NATIVES)
                    addCompletion(items, seen, native.name, vscode.CompletionItemKind.Function,
                        native.sig, range, "04", new vscode.SnippetString(`${native.name}($0)`), native.doc);
                for (const constant of CONSTANTS)
                    addCompletion(items, seen, constant, vscode.CompletionItemKind.Constant, "Warcraft III constant", range, "05");
                for (const type of BUILTIN_TYPES)
                    addCompletion(items, seen, type, vscode.CompletionItemKind.Class, "Warcraft III handle / enum type", range, "06");
            }
            for (const operator of BITWISE_OPERATORS)
                addCompletion(items, seen, operator.token, vscode.CompletionItemKind.Operator,
                    operator.detail, range, "08", new vscode.SnippetString(`${operator.token} $0`), operator.documentation);
            for (const generic of ["ObservableCollection", "CollectionChange", "Action", "Func", "Signal", "Pool", "Result", "ObservableValue"])
                addCompletion(items, seen, generic, vscode.CompletionItemKind.Class, "JASS# callback or collection type", range, "06");
            for (const keyword of KEYWORDS)
                addCompletion(items, seen, keyword, vscode.CompletionItemKind.Keyword, "JASS# keyword", range, "09");

            return documented(items, document, offset);
        }
    };

    context.subscriptions.push(
        vscode.languages.registerCompletionItemProvider({ language: "jasssharp" }, completionProvider, ".", " ")
    );

    const signatureProvider: vscode.SignatureHelpProvider = {
        async provideSignatureHelp(document, position) {
            const text = document.getText();
            const call = parseOpenCall(text, document.offsetAt(position));
            if (!call) return undefined;

            const chain = extensionChain(text.slice(text.lastIndexOf("\n", call.start) + 1, call.start));
            if (chain) call.owner = chain.receiver;
            const inferred = chain ? await chainedType(document, text, call.start, chain) :
                call.owner ? inferExpressionType(call.owner, text, call.start) : undefined;
            const ownerType = inferred ?? call.owner;
            const source = indexSource(document.uri.toString(), text);
            if (source) {
                if (call.name === "new" && !call.owner) {
                    call.creation = targetNewType(source, call.start);
                    if (!call.creation) return undefined;
                }
                const { name, args } = constructedType(call.creation ?? ownerType ?? "");
                const candidates = localSignatures(source, call.start, call.name, name,
                    call.creation ? "new" : !call.owner ? "implicit" : inferred ? "instance" : "static");
                if (candidates.length) {
                    const help = new vscode.SignatureHelp();
                    help.signatures = candidates.map(({ owner, member, parameters }) => {
                        const typeParameters = constructedType(owner.name + owner.detail.split(":")[0]).args;
                        const bind = (type: string) => specializeType(type, typeParameters, args);
                        const params = parameters.map(p => bind(p.detail) + " " + p.name);
                        const ctor = member.kind === "constructor" || member.kind === "struct";
                        const method = ctor ? owner.name : owner.name + "." + member.name;
                        const result = ctor ? "" : " : " + bind(member.detail.split(" · ")[1]?.split(" ").pop() ?? "");
                        const sig = new vscode.SignatureInformation(method + "(" + params.join(", ") + ")" + result, member.documentation?.text);
                        sig.parameters = params.map((p, i) => new vscode.ParameterInformation(p, parameters[i].documentation?.text));
                        return sig;
                    });
                    const active = help.signatures.findIndex(s => s.parameters.length > call.argumentIndex);
                    help.activeSignature = Math.max(0, active);
                    help.activeParameter = active < 0 ? 0 : call.argumentIndex;
                    return help;
                }
            }

            const functions = buildFunctionSignatures(document);
            const functionInfo = functions.get(call.name);
            const hasWarcraft3 = hasWarcraft3Using(text);
            const native = hasWarcraft3 ? nativeByName.get(call.name) : undefined;
            const member = hasWarcraft3 ? MEMBERS.find(m => m.name === call.name && m.kind === "Method") : undefined;
            const customMember = ownerType
                ? customMembersFor(text, ownerType).find(m => m.name === call.name && m.kind === "Method")
                : undefined;
            const standardMember = ownerType
                ? standardMembers(ownerType).find(m => m.name === call.name && m.kind === "Method")
                : undefined;
            let label: string;
            let parameters: string[];
            let documentation = "";

            if (inferred && !customMember && !standardMember && !(member && member.type === inferred)) {
                const matches = (await extensions(document, inferred)).filter(m => m.name === call.name);
                if (matches.length) {
                    const help = new vscode.SignatureHelp();
                    help.signatures = matches.map(method => {
                        const sig = new vscode.SignatureInformation(inferred + "." + method.name +
                            "(" + method.parameters.join(", ") + ") : " + method.ret,
                            method.documentation?.text ?? "Extension · " + method.namespace + "." + method.owner);
                        const names = parameterNames(method.parameters);
                        sig.parameters = method.parameters.map((p, i) =>
                            new vscode.ParameterInformation(p, method.documentation?.parameters[names[i]]));
                        return sig;
                    });
                    help.activeSignature = Math.max(0, matches.findIndex(m => m.parameters.length > call.argumentIndex));
                    help.activeParameter = call.argumentIndex;
                    return help;
                }
            }

            const target = (await symbols.references(document.uri)).at(document.uri.toString(),
                text.slice(0, call.start).trimEnd().length - 1)?.node;
            const docs = target && ["function", "method"].includes(target.kind) ? target.documentation : undefined;
            if (target && docs) {
                label = declarationLabel(target);
                parameters = target.children.filter(p => p.kind === "parameter").map(p => p.detail + " " + p.name);
                documentation = docs.text;
            } else if (customMember) {
                parameters = customMember.parameters;
                label = `${ownerType}.${customMember.name}(${parameters.join(", ")}) : ${customMember.type}`;
            } else if (functionInfo) {
                label = signatureFromFunction(functionInfo);
                parameters = functionInfo.parameters;
            } else if (native) {
                label = native.sig;
                parameters = splitParameters(native.sig.slice(native.sig.indexOf("(") + 1, native.sig.lastIndexOf(")")));
                documentation = native.doc;
            } else if (member) {
                label = `${member.name}(...) : ${member.ret}`;
                parameters = [];
            } else if (standardMember && call.owner) {
                label = `${call.owner}.${standardMember.name}(${standardMember.parameters.join(", ")}) : ${standardMember.ret}`;
                parameters = standardMember.parameters;
                documentation = "JASS# standard-library method";
            } else {
                return undefined;
            }

            const help = new vscode.SignatureHelp();
            const signature = new vscode.SignatureInformation(label, documentation);
            const names = parameterNames(parameters);
            signature.parameters = parameters.map((p, i) => new vscode.ParameterInformation(p, docs?.parameters[names[i]]));
            help.signatures = [signature];
            help.activeSignature = 0;
            help.activeParameter = parameters.length ? Math.min(call.argumentIndex, parameters.length - 1) : 0;
            return help;
        }
    };
    context.subscriptions.push(vscode.languages.registerSignatureHelpProvider({ language: "jasssharp" }, signatureProvider, "(", ","));

    const hoverProvider: vscode.HoverProvider = {
        async provideHover(document, position) {
            const range = document.getWordRangeAtPosition(position);
            if (!range) return undefined;
            const word = document.getText(range);
            const documentText = document.getText();
            const offset = document.offsetAt(range.start);
            if (isInsideCommentOrString(documentText, offset)) return undefined;
            const symbol = (await symbols.references(document.uri)).at(document.uri.toString(), offset)?.node;
            if (symbol?.documentation) {
                const content = new vscode.MarkdownString();
                content.appendCodeblock(declarationLabel(symbol), "jasssharp");
                content.appendText("\n\n" + symbol.documentation.text);
                return new vscode.Hover(content, range);
            }
            const hasWarcraft3 = hasWarcraft3Using(documentText);
            const native = hasWarcraft3 ? nativeByName.get(word) : undefined;
            const functionInfo = buildFunctionSignatures(document).get(word);
            const constant = hasWarcraft3 && constantNames.has(word);
            const member = hasWarcraft3 ? MEMBERS.find(m => m.name === word) : undefined;
            const standardMember = Object.values(STANDARD_LIBRARY_MEMBERS).flat().find(m => m.name === word);
            const cls = readClasses(documentText).find(c => c.name === word);
            const variables = visibleVariables(documentText, document.offsetAt(position));
            const variable = variables.filter(v => v.name === word).slice(-1)[0];

            let code: string | undefined;
            let description = "";
            if (native) { code = native.sig; description = native.doc; }
            else if (functionInfo) { code = functionInfo.signature; description = `Возвращаемый тип: ${functionInfo.returnType}`; }
            else if (member) { code = `${member.type}.${member.name} : ${member.ret}`; description = member.kind === "Method" ? "Нативный метод JASS#" : "Нативное свойство JASS#"; }
            else if (standardMember) { code = `${standardMember.name}(${standardMember.parameters.join(", ")}) : ${standardMember.ret}`; description = "Метод стандартной библиотеки JASS#"; }
            else if (cls) { code = `class ${cls.name}`; description = "Класс текущего исходного файла"; }
            else if (constant) { code = word; description = "Константа Warcraft III"; }
            else if (variable) { code = `${variable.type} ${variable.name}`; description = variable.isParameter ? "Параметр" : "Локальная переменная / поле"; }
            if (!code) return undefined;

            const markdown = new vscode.MarkdownString();
            markdown.appendCodeblock(code, "jasssharp");
            if (description) markdown.appendMarkdown(`\n\n${description}`);
            return new vscode.Hover(markdown, range);
        }
    };
    context.subscriptions.push(vscode.languages.registerHoverProvider({ language: "jasssharp" }, hoverProvider));

    const semanticLegend = new vscode.SemanticTokensLegend(
        ["namespace", "class", "type", "function", "method", "variable", "parameter", "property", "enumMember", "keyword"],
        ["declaration", "readonly", "static", "defaultLibrary"]
    );

    const semanticProvider: vscode.DocumentSemanticTokensProvider = {
        provideDocumentSemanticTokens(document) {
            const text = document.getText();
            const classes = readClasses(text);
            const functions = readFunctions(text, classes);
            const variables = readVariables(text, classes, functions);
            const variablesByName = new Map<string, VariableInfo[]>();
            for (const variable of variables) {
                const sameName = variablesByName.get(variable.name) ?? [];
                sameName.push(variable);
                variablesByName.set(variable.name, sameName);
            }
            const classNames = new Set(classes.map(c => c.name));
            const functionNames = new Set(functions.map(f => f.name));
            const customMembers = classes.flatMap(cls => readClassMembers(text, cls));
            const hasWarcraft3 = hasWarcraft3Using(text);
            const memberMethods = new Set([...(hasWarcraft3 ? MEMBERS.filter(m => m.kind === "Method").map(m => m.name) : []), ...customMembers.filter(m => m.kind === "Method").map(m => m.name)]);
            const memberProperties = new Set([...(hasWarcraft3 ? MEMBERS.filter(m => m.kind !== "Method").map(m => m.name) : []), ...customMembers.filter(m => m.kind === "Property").map(m => m.name)]);
            const declarationOffsets = new Map<number, { type: string; modifiers: string[] }>();

            for (const cls of classes) declarationOffsets.set(text.indexOf(cls.name, cls.start), { type: "class", modifiers: ["declaration"] });
            for (const fn of functions) declarationOffsets.set(fn.offset, { type: fn.isMethod ? "method" : "function", modifiers: ["declaration"] });
            for (const variable of variables) {
                declarationOffsets.set(variable.offset, {
                    type: variable.isParameter ? "parameter" : "variable",
                    modifiers: ["declaration"]
                });
            }

            const builder = new vscode.SemanticTokensBuilder(semanticLegend);
            for (const token of tokenize(text)) {
                if (token.kind !== "identifier") continue;
                const declaration = declarationOffsets.get(token.start);
                let type: string | undefined;
                let modifiers: string[] = [];

                if (declaration) {
                    type = declaration.type;
                    modifiers = declaration.modifiers;
                } else if (classNames.has(token.text)) {
                    type = "class";
                } else if (PRIMITIVE_TYPES.has(token.text.toLowerCase()) ||
                    (hasWarcraft3 && BUILTIN_TYPES.has(token.text.toLowerCase()))) {
                    type = "type";
                    modifiers = ["defaultLibrary"];
                } else if (KEYWORDS.has(token.text)) {
                    type = "keyword";
                } else if (hasWarcraft3 && nativeNames.has(token.text)) {
                    type = "function";
                    modifiers = ["defaultLibrary"];
                } else if (hasWarcraft3 && constantNames.has(token.text)) {
                    type = "enumMember";
                    modifiers = ["readonly", "defaultLibrary"];
                } else if (functionNames.has(token.text)) {
                    type = functions.find(f => f.name === token.text)?.isMethod ? "method" : "function";
                } else {
                    const currentFunction = functions
                        .filter(fn => fn.bodyStart !== undefined && fn.bodyEnd !== undefined &&
                            fn.bodyStart <= token.start && token.start <= fn.bodyEnd)
                        .sort((a, b) => b.offset - a.offset)[0];
                    const currentClass = classes
                        .filter(cls => cls.bodyStart <= token.start && token.start <= cls.bodyEnd)
                        .sort((a, b) => b.start - a.start)[0];
                    const visibleVariable = (variablesByName.get(token.text) ?? [])
                        .filter(variable => isVariableVisibleAt(variable, token.start, currentFunction, currentClass))
                        .sort((a, b) => b.offset - a.offset)[0];

                    if (visibleVariable) {
                        type = visibleVariable.isParameter ? "parameter" : "variable";
                    } else {
                        const previous = text.slice(0, token.start).trimEnd();
                        if (previous.endsWith(".")) {
                            if (memberMethods.has(token.text)) type = "method";
                            else if (memberProperties.has(token.text)) type = "property";
                        }
                    }
                }

                if (type) {
                    const start = document.positionAt(token.start);
                    const tokenTypeIndex = semanticLegend.tokenTypes.indexOf(type);
                    if (tokenTypeIndex < 0) continue;
                    const tokenModifierMask = modifiers.reduce((mask, modifier) => {
                        const modifierIndex = semanticLegend.tokenModifiers.indexOf(modifier);
                        return modifierIndex < 0 ? mask : mask | (1 << modifierIndex);
                    }, 0);
                    builder.push(start.line, start.character, token.end - token.start, tokenTypeIndex, tokenModifierMask);
                }
            }
            return builder.build();
        }
    };
    context.subscriptions.push(vscode.languages.registerDocumentSemanticTokensProvider({ language: "jasssharp" }, semanticProvider, semanticLegend));

    const formatter: vscode.DocumentFormattingEditProvider = {
        provideDocumentFormattingEdits(document, options) {
            const original = document.getText();
            const eol = document.eol === vscode.EndOfLine.CRLF ? "\r\n" : "\n";
            const lines = original.split(/\r\n|\n|\r/);
            const unit = options.insertSpaces ? " ".repeat(Math.max(1, options.tabSize)) : "\t";
            const output: string[] = [];
            let indent = 0;
            let inBlockComment = false;

            for (const rawLine of lines) {
                const trimmed = rawLine.trim();
                if (!trimmed) { output.push(""); continue; }

                const structure = structuralBraces(rawLine, inBlockComment);
                inBlockComment = structure.inBlockComment;
                let leadingClosers = 0;
                let consumed = rawLine.search(/\S/);
                if (consumed < 0) consumed = rawLine.length;
                for (const brace of structure.braces) {
                    if (brace.char !== "}" || rawLine.slice(consumed, brace.index).trim() !== "") break;
                    leadingClosers++;
                    consumed = brace.index + 1;
                }
                const lineIndent = Math.max(0, indent - leadingClosers);
                const elseOpen = /^\}\s*else\b([\s\S]*?)\{\s*(\/\/.*)?$/.exec(trimmed);

                if (elseOpen && structure.braces.some(b => b.char === "{")) {
                    const suffix = elseOpen[2] ? ` ${elseOpen[2]}` : "";
                    output.push(unit.repeat(lineIndent) + `} else${elseOpen[1].trimEnd()}`);
                    output.push(unit.repeat(lineIndent) + `{${suffix}`);
                    indent = Math.max(0, indent + structure.braces.filter(b => b.char === "{").length - structure.braces.filter(b => b.char === "}").length);
                    continue;
                }

                const trailingOpen = [...structure.braces].reverse().find(b => b.char === "{");
                const hasCloseOnSameLine = structure.braces.some(b => b.char === "}" && (!trailingOpen || b.index > trailingOpen.index));
                if (trailingOpen && trailingOpen.index === rawLine.lastIndexOf("{") && !hasCloseOnSameLine && !inBlockComment) {
                    const header = rawLine.slice(0, trailingOpen.index).trim();
                    const tail = rawLine.slice(trailingOpen.index + 1).trim();
                    if (header) output.push(unit.repeat(lineIndent) + header);
                    output.push(unit.repeat(lineIndent) + `{${tail ? ` ${tail}` : ""}`);
                } else {
                    output.push(unit.repeat(lineIndent) + trimmed);
                }

                const delta = structure.braces.filter(b => b.char === "{").length - structure.braces.filter(b => b.char === "}").length;
                indent = Math.max(0, indent + delta);
            }

            const formatted = output.join(eol);
            if (formatted === original) return [];
            return [vscode.TextEdit.replace(new vscode.Range(document.positionAt(0), document.positionAt(original.length)), formatted)];
        }
    };
    context.subscriptions.push(vscode.languages.registerDocumentFormattingEditProvider({ language: "jasssharp" }, formatter));

    const onTypeFormatter: vscode.OnTypeFormattingEditProvider = {
        provideOnTypeFormattingEdits(document, position, character, options) {
            if (character !== "}") return [];
            const currentLine = document.lineAt(position.line).text;
            const leadingWhitespace = /^\s*/.exec(currentLine)?.[0].length ?? 0;
            const typedColumn = position.character - 1;
            if (typedColumn !== leadingWhitespace || currentLine[typedColumn] !== "}") return [];

            const precedingText = document.getText(new vscode.Range(new vscode.Position(0, 0), new vscode.Position(position.line, 0)));
            let depth = 0;
            let inBlockComment = false;
            for (const line of precedingText.split(/\r\n|\n|\r/)) {
                const structure = structuralBraces(line, inBlockComment);
                inBlockComment = structure.inBlockComment;
                depth = Math.max(0, depth + structure.braces.filter(b => b.char === "{").length - structure.braces.filter(b => b.char === "}").length);
            }

            const unit = options.insertSpaces ? " ".repeat(Math.max(1, options.tabSize)) : "\t";
            const expectedIndent = unit.repeat(Math.max(0, depth - 1));
            const range = new vscode.Range(position.line, 0, position.line, leadingWhitespace);
            return [vscode.TextEdit.replace(range, expectedIndent)];
        }
    };
    context.subscriptions.push(vscode.languages.registerOnTypeFormattingEditProvider({ language: "jasssharp" }, onTypeFormatter, "}"));
}

function structuralBraces(line: string, initialBlockComment: boolean): { braces: Array<{ char: string; index: number }>; inBlockComment: boolean } {
    const braces: Array<{ char: string; index: number }> = [];
    let inBlockComment = initialBlockComment;
    let state: "normal" | "string" | "char" | "lineComment" = "normal";
    let escaped = false;

    for (let i = 0; i < line.length; i++) {
        const ch = line[i], next = line[i + 1];
        if (inBlockComment) {
            if (ch === "*" && next === "/") { inBlockComment = false; i++; }
            continue;
        }
        if (state === "lineComment") break;
        if (state === "string" || state === "char") {
            if (escaped) escaped = false;
            else if (ch === "\\") escaped = true;
            else if ((state === "string" && ch === '"') || (state === "char" && ch === "'")) state = "normal";
            continue;
        }
        if (ch === "/" && next === "/") { state = "lineComment"; i++; continue; }
        if (ch === "/" && next === "*") { inBlockComment = true; i++; continue; }
        if (ch === '"') { state = "string"; continue; }
        if (ch === "'") { state = "char"; continue; }
        if (ch === "{" || ch === "}") braces.push({ char: ch, index: i });
    }
    return { braces, inBlockComment };
}
