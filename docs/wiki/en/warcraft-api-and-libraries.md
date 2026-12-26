# Warcraft API and standard libraries

## Warcraft III versions

The project's documented API baseline is Warcraft III Reforged 3.0.x.

- [3.0.0 API](../../warcraft-3-0-0.md) — attack reset, ability cooldown control, auras, and special-effect animations.
- [3.0.1 API](../../warcraft-3-0-1.md) — talent reset, filtered random item selection, healing, effect removal, camera settings, and Blz-prefixed equipment API variants.

Patch 3.0.1 introduced Blz-prefixed variants of several equipment functions. Prefer the Blz names in new code. Legacy names remain in the catalog for compatibility, but their future availability in the runtime is not guaranteed.

Do not automatically register hidden or third-party natives. W3CE, UJAPI, and other projects may add their own extensions. A declaration in a third-party common.j does not prove that a function exists in the regular Warcraft III client.

## Importing the API

In wc3 mode, Warcraft API symbols are available in the standard project context. In headless mode, import them explicitly:

~~~csharp
using Warcraft3;
~~~

The compiler knows Warcraft types, native signatures, constants, and extended members. This is static metadata; it does not emulate the Warcraft III runtime in a standalone Lua program.

## Standard libraries

Library sources live in standard-library/ and are embedded into the compiler.

| Module | Purpose |
|---|---|
| [BitFlags](../../../standard-library/BitFlags.w3js) | Test or update flags in an integer mask |
| [TileGrid](../../../standard-library/TileGrid.w3js) | Grid coordinates and rectangular tile regions |
| Math | Mathematical functions, interpolation, clamping, and angles |
| Vectors | Vector2, Vector3, and vector operations |
| Geometry | Circle, Rect2, and LineSegment2 |
| Strings | UTF-8-aware string operations |
| Timers | Warcraft timer wrapper with lifecycle management |
| Groups | Warcraft unit group wrapper and enumeration |
| Abilities | Ability levels, cooldowns, and generic ability fields |
| Frames | Base Frame wrappers and typed UI controls |
| Colors | RGBA, conversions, text markup, and application to Warcraft objects |
| FloatingText | Floating text tag management |
| Lightning | Lightning creation, movement, and styling |
| Effects | Special-effect removal |
| Inventory | Equipment, bags, talents, and RPG components |
| RpgStats | Combat and RPG statistics |
| Camera | Camera settings and hotkey target lock |
| Audio | Thematic music settings |

Detailed pages: [Frames](../../frames.md), [Timers](../../timers.md), [Groups](../../groups.md), [Abilities](../../abilities.md), [Inventory/RPG](../../inventory-rpg.md), [RPG Stats](../../rpg-stats.md), [Colors](../../colors.md), [Effects](../../effects.md), [Floating Text](../../floating-text.md), [Lightning](../../lightning.md), and [Camera/Audio](../../camera-audio.md).

### TileGrid

Import `TileGrid` with `using TileGrid;`. The method `tile.Offset(dx, dy)` returns a new cell. `ManhattanDistance` counts horizontal and vertical steps. `IsAdjacent` checks for a shared side and excludes diagonals.

The region `new TileBounds(0, 0, 10, 10)` includes coordinates 0 through 9 on each axis. `Contains` checks membership and `IsEmpty` detects empty regions. `Intersects` returns `false` when regions only touch at the boundary.

### BitFlags

With `using BitFlags;`, `flags.HasAllFlags(mask)` checks for every bit in the mask and `flags.HasAnyFlag(mask)` checks for at least one. For a zero mask the results are `true` and `false` respectively. The methods `WithFlags`, `WithoutFlags` and `ToggleFlags` return a new integer. Assign it back to keep the result.

~~~csharp
flags = flags.WithoutFlags(Cast).WithFlags(Move);
~~~

## Object-data fields

Generic field natives use typed handle field types for abilities, units, items, and their variants. See [Object-data field constants](../../object-data-fields.md).

## Reforged gameplay statistics

Ability Amp, Ability Vamp, Ability Speed, Mana Efficiency, critical statistics, and Resolve should not be represented by invented native functions. Support must rely on confirmed fields, natives, or a documented gameplay-data interface.

See [Reforged gameplay stats](../../reforged-gameplay-stats.md).

## Adding a native

A new declaration must be kept consistent across several layers:

1. NativeSigs.cs — signature, return type, and parameter types for semantic analysis.
2. Runtime/NativeCatalog.cs — Warcraft API symbol catalog, but only if the function belongs to the target runtime.
3. src/jasssharp-vscode/src/completion.ts — editor completion and signature.
4. Smoke/unit tests — recognition, type validation, and generated Lua.
5. Documentation — game version, source, limitations, and examples.

Do not guess a signature from a function name. Verify it against the current common.j and official patch notes. Disputed or hidden functions require confirmation in the target game client.


Full audit report: [Warcraft API audit 0.1.1](../../warcraft-api-audit-0.1.1.en.md).
