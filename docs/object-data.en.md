# Map objects and portable gameplay in JASS# 0.2.0

[Русский](object-data.md) · [Declarations](../samples/objects/src/MapUnits.w3js) · [Portable simulation](../samples/portable/src/Simulation.w3js)

## Declare an object

```csharp
namespace MapUnits
{
    using Warcraft3.ObjectData;

    const int Guardian = ObjectData.Unit('hfoo', 'h001',
        Name("Guardian"), Health(850), Speed(300));
}
```

Import MapUnits from your entry module and pass MapUnits.Guardian as an integer rawcode. The compiler evaluates initializers before emitting Lua. Equal base and destination IDs edit an original object. Different IDs define a custom object.

| Initializer | File | Level and column | Shortcuts |
|---|---|---|---|
| Unit | w3u | — | Name, Health, Speed |
| Item | w3t | — | Name |
| Ability | w3a | Yes | Name, Levels |
| Buff | w3h | — | — |
| Upgrade | w3q | Yes | — |
| Doodad | w3d | Variation since v2 | — |
| Destructible | w3b | — | — |

Use Int, Real, Unreal or Text with a field rawcode, value and optional level and column. For example, `Int('amcs', 65, 2)` sets level 2 mana cost. Data A uses column 1. Use literals. Field values are type checked, but prototype-specific SLK validation is not yet available.

## Build and inspect

```powershell
jasssharp objects samples/objects
jasssharp catalog samples/objects/bin/objects/war3map.w3u
jasssharp map --project samples/portable
```

- objects exports all declarations in src into standalone v2 tables under bin/objects. It does not merge a base map or remove stale categories.
- catalog prints a JASS# namespace for the IDs in one extracted table. Names like MapUnits.Id_h001 are independent of localization. Use a unique namespace before importing generated code.
- A wc3 map build merges reachable declarations into a staging copy. Supply your own map folder with war3map.w3i and a packer for samples/objects. No game assets are bundled.
- check, build, symbols and headless builds expose constants without writing map data. Save the source to refresh VS Code rawcode and category suggestions.

Versions 1–3 preserve non-default sets, untouched fields and end IDs. Updates target flags 0 and match field, level and column. Base conflicts fail. Removing a declaration never deletes an existing base map object.

Folder builds create missing files. Archive builds verify injected bytes by re-extraction. An extraction failure stops the build unless the member was explicitly declared absent, for example `"newObjectFiles": ["war3map.w3a"]` in jasssharp.json. Only list known missing files because an unreadable listed file will be rebuilt from scratch in the output.

## Portable modules

- Timing supplies Cooldown.TryStart and Interval.Advance. Pass simulation time explicitly. Intervals retain the remainder across frames.
- Randomness supplies seeded RandomStream instances, Chance with a probability in [0, 1] and Choose(weight, previousTotal) for incremental weighted selection.
- Targeting supplies Aim2.InCone with a full angle in degrees, SweptHit for continuous segment checks and InterceptTime for constant target velocity and projectile speed. Import Math for Vector2. A negative time means no solution. Otherwise aim at `target + velocity * t`.

The portable example runs under Lua 5.3 with no game bindings. See [WarRaft/w3abdhqtu-rs](https://github.com/WarRaft/w3abdhqtu-rs) for binary format notes.
