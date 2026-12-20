# Warcraft III API audit for JASS# 0.1.1

Audit date: 13 December 2026.

## Result

Among the sources reviewed, Warcraft III Reforged 3.0.1 is the latest published game version. The 0.1.1 branch must not add unverified APIs merely because they appear in a third-party common.j or community project.

Primary references:

- [Official Forsaken Kingdom patch notes / versions 3.0.0 and 3.0.1](https://us.forums.blizzard.com/en/warcraft3/t/warcraft-iii-reforged-forsaken-kingdom-patch-notes/38400) — 3.0.0 was released on 12 September 2026 and 3.0.1 on 7 October 2026; the World Editor section lists native additions and renames.
- [Warcraft III patch information](https://warcraft.wiki.gg/wiki/Warcraft_III_patch_information)
- [JassDoc Reforged](https://www.wc3jass.com/login/jassdoc.php) — common.j revision information as reported by the site.
- [W3CE common.j](https://github.com/Warcraft-III-Community-Edition/W3CE/blob/main/Scripts/common.j) — useful for comparison, but includes Warcraft III Community Edition extensions.

## Verified 3.0.0 and 3.0.1 coverage

All reviewed 3.0.0/3.0.1 functions are present in NativeSigs, NativeCatalog, and VS Code completion. A dedicated unit test now validates the signatures and registration of 40 functions from these changes.

The reviewed groups include:

- Attack cooldown reset, ability cooldown control, and aura enable/disable.
- Special-effect animation control.
- Talent reset, filtered random item selection, and healing through BlzUnitHeal.
- Effect removal through BlzRemoveEffect.
- Camera hotkey target-lock settings and absolute thematic music volume.
- Blz-prefixed equipment and inventory functions: equipped-item queries, slot checks, equip/unequip operations, equipment type, item tag, and item color.

Important signatures:

| Native | Return type and parameters |
|---|---|
| BlzUnitHeal | float(unit, unit, float, bool, bool) |
| BlzRemoveEffect | void(effect) |
| ChooseRandomItemExWithFilterAndIncludes | int(itemtype, int, equipmentType, itemTag, bool, bool) |
| BlzResetUnitTalents | void(unit) |
| BlzGetCameraAllowsHotkeyTargetLock | bool() |
| SetThematicMusicAbsoluteVolume | void(int) |

The 3.0.1 documentation retains an important compatibility warning: prefer Blz-prefixed equipment function names in new code. Legacy names remain in the catalog for compatibility, but the patch notes indicate they may be removed in a future update.

## Deliberately excluded APIs

A comparison with third-party catalogs reveals functions that must not automatically be treated as part of the supported retail API:

- BlzFourCC2S and BlzS2FourCC — commented-out declarations; do not register them as working natives.
- BlzDeleteHeroAbility — historical/removed declaration, not confirmed as an available native in the target runtime.
- BlzGetDestructableSkin and BlzSetDestructableSkin — hidden/non-portable APIs; do not add without verification in the target client.
- Ce-prefixed functions — Warcraft III Community Edition extensions, not standard retail API.
- RequestExtra* and other functions from third-party catalogs — exclude unless confirmed in the official runtime.

W3CE common.j contains additional types and natives that are not available in the regular client. It is useful for research, but is not sufficient evidence for registering an API in JASS#.

## FourCC

The Warcraft III Lua runtime exposes a FourCC helper. The string conversion natives BlzFourCC2S and BlzS2FourCC should not be treated as a reliable replacement.

JASS# now recognizes FourCC(string) and folds the call at compile time when its argument is a four-ASCII-character string literal:

~~~csharp
int footmanId = FourCC("hfoo");
~~~

The generated Lua contains the numeric rawcode ID, not a runtime FourCC call. For a dynamic string, the call remains at runtime:

~~~csharp
int objectId = FourCC(configuredRawcode);
~~~

Rawcode literals such as 'hfoo' and named standard-library constants in Warcraft3.Units / Warcraft3.Abilities are available. The old compiler-specific J.Units / J.Skills expressions have been removed.

## API maintenance checklist

When adding or changing a retail native, update:

1. src/JassSharp.Compiler/NativeSigs.cs
2. src/JassSharp.Compiler/Runtime/NativeCatalog.cs
3. src/jasssharp-vscode/src/completion.ts
4. tests/fixtures and/or tests/JassSharp.Compiler.Tests
5. Documentation with the source and game version

An API present in only one catalog is an incomplete integration. Do not add hidden natives or third-party mod functions without independent confirmation.
