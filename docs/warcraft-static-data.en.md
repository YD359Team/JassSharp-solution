# Warcraft III static data

## Purpose

The standard rawcode catalog should not be compiler-specific syntax. It belongs in the JASS# standard library.

The first migration step moves the previously supported unit and ability entries into:

- `standard-library/Warcraft3.Units.w3js`;
- `standard-library/Warcraft3.Abilities.w3js`.

Usage:

```csharp
using Warcraft3;
using Warcraft3.Units;
using Warcraft3.Abilities;

int unitType = Footman;
int abilityType = Bloodlust;

// Fully qualified names are also supported:
int heroType = Warcraft3.Units.Paladin;
int skillType = Warcraft3.Abilities.Bladestorm;
```

Rawcode literals in `const int` declarations are folded into integer values by the compiler. Imported constants are substituted at their use sites, so the catalog creates no runtime tables, requires no Lua lookup, and has no initialization-order dependency.

## Current limitations

This is a migration of the existing catalog, not a complete catalog of every Warcraft III object. The initial entries cover only units and abilities present in the previous implementation. A missing rawcode does not imply that the object does not exist in the game.

The catalog does not yet describe Object Editor fields, ability levels, costs, models, dependencies, balance values, or other Object Data. That requires a separate Object Data model.

## Next architectural step

Keep three data sources separate:

1. **Built-in catalog** — verified standard game rawcodes and metadata.
2. **Map object data** — objects created or modified in the Object Editor for a particular map.
3. **Project catalog** — project-owned declarations, including objects from third-party systems and mods.

The extended catalog should use a structured source format with metadata:

- rawcode;
- category and subcategory;
- name and localized names, when provided by the source;
- origin: retail, expansion, custom map, or mod;
- game/data-package version;
- verification status and primary-source reference.

A generator should produce ordinary `.w3js` namespace modules from that source and validate:
- four-character rawcode validity;
- duplicate rawcodes within a data scope;
- conflicting identifiers;
- unknown or unverified entries;
- deterministic output across repeated generation.

Generated files must be deterministic and checked by CI. Manually editing generated files should not be the primary way to add objects.

## Compatibility

The old compiler-specific expressions `J.Units.*` and `J.Skills.*` have been removed. Use `Warcraft3.Units.*` and `Warcraft3.Abilities.*`, or import the corresponding namespaces.

Map-specific custom rawcodes can still be declared using rawcode literals or project-owned `const int` declarations.
