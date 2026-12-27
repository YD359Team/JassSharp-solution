# JASS# 0.3.0 development roadmap

## Portability

The same language and type rules apply to standalone Lua programs and Warcraft III maps. Each new language feature needs a headless example or test that runs without game files. Lua 5.3 is the current runtime test target. Other Lua hosts may require adapters and separate compatibility tests.

Keep engine dependencies at the edge of a module.

| Concern | Portable code | Host integration |
| --- | --- | --- |
| Time and events | Advance the simulation by a supplied delta, invoke typed callbacks | Game timer, server tick or Lua application loop |
| Combat and movement | Resolve damage, trajectories and collision using data and coordinates | Map unit handles to entities, play effects and sounds |
| Persistence | Define schemas, migrations and serialization | Supply storage and synchronization for the host |
| Diagnostics | Map generated Lua locations to source locations | Send reports to a console, editor or game UI |

The [sensor example](samples/telemetry/src/Telemetry.w3js) accepts ordinary Lua callbacks. The [portable simulation](samples/portable/src/Simulation.w3js) exercises the same syntax in gameplay code. CI runs both.

## Language and tooling

- [x] Support compile-time values, pure functions and static math methods with `constexpr`. Test folded and dynamic calls in standalone Lua.
- [x] Add extension methods that compile to direct calls. Exercise Math and BitFlags in the portable sample.
- [x] Support readonly structs and replace eligible local values with scalar components. Test [TileGrid](samples/structs/src/Tiles.w3js) in standalone Lua.
- [ ] Evaluate standard library tree shaking and specialized iteration with generated Lua tests.
- [x] Infer parameters from callback signatures and support expression lambdas.
- [ ] Share semantic analysis between the compiler and editor. Preserve source locations during lowering.
- [x] Introduce user-defined generic classes with typed signals, reusable pools, results and observable values.
- [ ] Extend generics to methods, interfaces, constraints and generic base classes.
- [x] Add instance properties, interface contracts and accessor support in the editor.
- [x] Resolve class method and constructor overloads at compile time. Support `base(...)` and `this(...)`.
- [x] Emit collection helpers only when needed and share them across namespaces in each Lua script.
- [x] Support [object initializers](samples/initializers/src/Heroes.w3js) with ordered writes and single evaluation of each expression.
- [x] Complete project and library modules after `using` and suggest writable project members in object initializers.
- [x] Support [collection initializers](samples/collections/src/Loadout.w3js) with single evaluation of each expression.
- [x] Infer constructor targets for `new()` and `new(args)` in typed contexts, including collection elements.
- [ ] Design typed Lua imports and exports with explicit naming. Test integration with an existing host module.
- [ ] Evaluate multiple return values, destructuring and null-safe access. Cover false, nil and single evaluation of side effects.

## Libraries and adapters

- [x] Support typed instance events, observable collections, button clicks and timer ticks.
- [x] Add event contracts on interfaces and a portable one-way property binding.
- [x] Expose typed unit, slider, checkbox and edit box events with explicit trigger ownership.
- [ ] Extend portable effects with stacking policies and cancellation.
- [ ] Implement projectile movement and collision. Verify the same simulation with fixed time steps and reproducible inputs.
- [ ] Add serialization and versioned save data, followed by Warcraft-specific storage and multiplayer synchronization.
- [ ] Extend map data support with region catalogs, resource validation and editor navigation.

Unchecked items are design candidates. Syntax and release scope remain open until examples and tests establish their behavior.
