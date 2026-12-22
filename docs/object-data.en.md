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
| Unit | w3u | — | Name, Health, Mana, Speed, GoldCost, LumberCost |
| Item | w3t | — | Name |
| Ability | w3a | Yes | Name, Levels, ManaCost, Cooldown, CastRange, Duration |
| Buff | w3h | — | — |
| Upgrade | w3q | Yes | — |
| Doodad | w3d | Variation since v2 | — |
| Destructible | w3b | — | — |

Use Int, Real, Unreal or Text with a field rawcode, value and optional level and column. For example, `Int('amcs', 65, 2)` sets level 2 mana cost. Data A uses column 1. Use literals.

## SLK field validation

Level-specific ability helpers take the value and a one-based level. For example, `Cooldown(4.5, 2)` writes `Unreal('acdn', 4.5, 2)` and `ManaCost(65, 2)` writes `Int('amcs', 65, 2)`. For units, `Mana(200)` sets maximum mana.

Add the categories you need to `jasssharp.json`. Supply UTF-8 tables from your game version at these project-relative paths.

```json
{
  "objectMetadata": {
    "Unit": "metadata/UnitMetaData.slk",
    "Item": "metadata/UnitMetaData.slk",
    "Ability": "metadata/AbilityMetaData.slk"
  }
}
```

In wc3 mode, `check` validates the current file, `build` loads project sources and `map` checks declarations included in the map. The `objects` command validates all declarations in src before export. Categories without a configured table keep normal literal checks.

Required columns are `ID` and `type`. The compiler checks known storage types, the `data` column, the presence of ability levels according to `repeat`, prototype restrictions in `useSpecific` and `notSpecific`, and item and unit eligibility flags. It does not evaluate formulas or validate numeric limits, hero vs building subtypes or the storage type of unknown editor types. [WarRaft SYLK notes](https://github.com/WarRaft/slk-rs).

### VS Code suggestions

Configure the Ability table and open a trusted workspace with the 0.2.0 compiler. Place the cursor after the second comma in `ObjectData.Ability('AHbz', 'A001', …)` and press Ctrl+Space. Type a field ID or name. For an unreal field with data=2, selecting `Hbz2` inserts `Unreal('Hbz2', 0.0, 1, 2)`. Use Tab to edit the value and level.

The command `jasssharp objects fields . Ability AHbz` reads saved configuration and tables and returns JSON for that prototype even while editing incomplete code. Use `--config file.json` for another configuration. Without metadata the built-in helpers remain available. Only known storage types and four-character IDs containing ASCII letters, digits or underscores are suggested.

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

## Object Editor exchange

First export the sample tables as shown above. Choose a new output file and an unused directory for extraction.

```powershell
jasssharp objects pack samples/objects/bin/objects objects.w3o
jasssharp objects split objects.w3o extracted
jasssharp catalog extracted/war3map.w3u
```

A v1 .w3o contains every recognized war3map table found in the input folder. Use a clean folder to avoid stale tables. The commands refuse to overwrite a file or an existing directory.

For an extracted map, `jasssharp catalog map/war3map.w3u --wts map/war3map.wts` resolves names such as TRIGSTR_003 in comments. Missing references are kept verbatim. The WTS file stays unchanged.

## Portable modules

- Timing supplies Cooldown.TryStart and Interval.Advance. Pass simulation time explicitly. Intervals retain the remainder across frames.
- Randomness supplies seeded RandomStream instances, Chance with a probability in [0, 1] and Choose(weight, previousTotal) for incremental weighted selection.
- Targeting supplies Aim2.InCone with a full angle in degrees, SweptHit for continuous segment checks and InterceptTime for constant target velocity and projectile speed. Import Math for Vector2. A negative time means no solution. Otherwise aim at `target + velocity * t`.

The portable example runs under Lua 5.3 with no game bindings. See [WarRaft/w3abdhqtu-rs](https://github.com/WarRaft/w3abdhqtu-rs) for binary format notes.

## Stats and rewards

```csharp
Stat attack = new Stat(100.0);
attack.Set(1, 20.0, 0.0, 1.0);
attack.Set(2, 0.0, 25.0, 1.0);
attack.Set(3, 0.0, 0.0, 0.5);
float damage = attack.Value();
attack.Remove(3);
```

- `using Stats;` — the first Set argument identifies the source. Reapplying it replaces its contribution. Flat bonuses are summed before additive percentages and multiplicative factors. Damage is 75 before Remove(3) and 150 afterwards.
- `using Loot;` and `using Randomness;` — add IDs and positive weights with LootTable.Add. Roll(random, fallback) selects one ID or returns fallback for an empty table.
- `using Easing;` — Ease.Progress(elapsed, duration) returns a fraction between 0 and 1. Pass it to InQuad, OutQuad, InOutCubic, InOutSine or OutBack. OutBack can overshoot 1.

## Attack phases and events

[Simulation.Strike](../samples/portable/src/Simulation.w3js) models a three-phase attack. No damage occurs before 0.5 seconds. On entering the strike phase, a one-shot listener receives 40.

- `using StateMachine;` — create `new StateGraph(0)` and register directed edges with `Allow(0, 1)` and `Allow(1, 2)`. Duplicate edges and self loops are rejected. `CanChange` checks the edge. A successful `TryChange` updates `Previous()` and `Current()` and resets `Elapsed()`. Pass time with `Advance(delta)`. Nonpositive deltas are ignored.
- `using Events;` — create an `IntSignal` per channel. `Subscribe` and `Once` take an `Action<int>` and return a token for `Unsubscribe`. `Emit(value)` calls handlers in order. New subscriptions start with the next emission, including nested emissions. Cancellation and `Clear()` take effect immediately. One-shot listeners are removed before invocation.

## Time, effects and pathfinding

These modules run without Warcraft III. Use consistent time units, such as seconds. See [Simulation.w3js](../samples/portable/src/Simulation.w3js) for imports.

### Scheduler

```csharp
Timeline clock = new Timeline();
int timer = clock.Every(0.5, (int ticks) => { Print(ticks); });
clock.Advance(1.25);
clock.Advance(0.25);
clock.Cancel(timer);
```

The callback receives 2, then 1. Tasks run in registration order. `After(delay, callback)` fires once. A negative delay or nonpositive period returns ID 0. `Cancel` and `Clear` act immediately. Tasks added from callbacks start on the next step. Nested calls to `Advance` are ignored.

### StatusEffects

Create one `EffectSet` per target. `Apply(7, 3.0, 2, 0.5)` adds effect 7 for three seconds with two stacks maximum and a half-second period. Reapplying refreshes the duration and retains progress if the period is unchanged. A zero period disables ticks. `Advance(delta, onTick)` passes the ID, stack count and ticks including any tick exactly at expiry. Use `Remove(id)` to dispel. Effects added during a callback start on the next step.

### SpatialGrid

Create a grid with `new PointGrid(128.0)`. Use `Set(id, x, y)` to insert or move a point and `Remove(id)` to delete it. `Within(x, y, radius)` returns IDs inside or on the circle in unspecified order. For synchronized selection use `Nearest(x, y, radius, fallback)` with identical input on all clients. The lower ID wins ties.

### Pathfinding

```csharp
GridPathfinder map = new GridPathfinder(5, 4);
map.SetBlocked(map.Cell(2, 0), true);
List<int> path = map.Find(map.Cell(0, 0), map.Cell(4, 0));
```

A* uses four directions and uniform step costs. Each dimension must be between 1 and 46340. Coordinates are zero-based. `Cell` returns -1 outside the grid. Convert IDs back using `X` and `Y`. Paths include both endpoints. Blocked endpoints and unreachable goals yield an empty list. Supply your own walkability data.
