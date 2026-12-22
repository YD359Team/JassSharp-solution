# Warcraft III static data

## Purpose

The standard rawcode catalog should not be compiler-specific syntax. It belongs in the JASS# standard library.

The first migration step moves the previously supported unit and ability entries into:

- `standard-library/Warcraft3.Units.w3js`;
- `standard-library/Warcraft3.Abilities.w3js`.

Usage:

```csharp
using Warcraft3;

int unitType = Warcraft3.Units.Footman;
int abilityType = Warcraft3.Abilities.Bloodlust;
int heroType = Warcraft3.Units.Paladin;
int skillType = Warcraft3.Abilities.Bladestorm;
```

Rawcode literals in `const int` declarations are folded into integer values by the compiler. Fully qualified references to imported rawcode constants are substituted at their use sites. The catalog creates no runtime tables and requires no Lua lookup.

## Current limitations

This is a migration of the existing catalog, not a complete catalog of every Warcraft III object. The initial entries cover only units and abilities present in the previous implementation. A missing rawcode does not imply that the object does not exist in the game.

Use [Warcraft3.ObjectData](object-data.en.md) to define custom objects. The `catalog` command generates constants from an extracted map table and supports `--wts` for localized names.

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
