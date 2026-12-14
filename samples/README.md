# JASS# Warcraft III samples

These examples target Warcraft III Reforged 3.0.1+ and the Lua map-script runtime.

## Compile the samples

From the repository root:

```powershell
dotnet run --configuration Release --project src/JassSharp.Compiler -- build samples/features.w3js
dotnet run --configuration Release --project src/JassSharp.Compiler -- build samples/fireball.w3js
```

The generated Lua files are written to `samples/bin`. The smoke-test workflow compiles both published samples.

## `features.w3js`

A compact syntax/API example. It creates a Paladin for Player 0, exercises the native-backed unit properties and the `Print` helper, and demonstrates the `[Trace]` attribute.

## `fireball.w3js`

A small unit-target spell example:

- Create a custom unit-target ability in the Object Editor with rawcode `A000`.
- The sample grants that ability to its demonstration Paladin.
- `EVENT_PLAYER_UNIT_SPELL_EFFECT` is registered for Player 0 through the native `TriggerRegisterPlayerUnitEvent` (the demonstration hero also belongs to Player 0).
- The spell uses `GetSpellTargetUnit`, `UnitDamageTarget`, and the Warcraft magic/fire damage constants.
- The visual effect is retained in a hashtable keyed by its cleanup timer, then destroyed after two seconds. This keeps simultaneous casts independent and avoids leaking effect handles.
- The model path is a map asset dependency. Ensure `Abilities\\Spells\\Other\\Incinerate\\FireLordDeathExplode.mdl` exists in the target map/archive or replace it with an imported model path.

The sample intentionally creates a demonstration hero at map initialization. Remove that block when integrating the spell into an existing map.

## Building a map

The included `jasssharp.json` is a starter configuration, not a complete distributable map project. Set `map` to an existing project folder or base `.w3x` archive and configure the required MPQ toolchain before using `jasssharp map`. The `game` path is optional for compile-only checks but is required for launch workflows.
