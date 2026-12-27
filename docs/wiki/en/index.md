# JASS# — Wiki

JASS# is a statically checked, C#-style language for standalone Lua projects and Warcraft III mods. In `headless` mode, the host controls execution and I/O.

## 0.3.0

[Collections](language-reference.md#collection-initializers) · [Documentation in IntelliSense](tooling-and-tests.md#documentation-in-intellisense)

[Extension methods](language-reference.md#extension-methods) · [constexpr](language-reference.md#constexpr)

[Events and observable collections](events.md)

[Lambdas and Lua hosts](language-reference.md)

## New in 0.2.0

[Map objects, rawcode import and portable modules](../../object-data.en.md)

## Sections

1. [Getting started](getting-started.md) — prerequisites, project layout, first map, and headless projects.
2. [Language reference](language-reference.md) — types, functions, classes, arrays, loops, operators, hooks, and raw Lua.
3. [Warcraft API and libraries](warcraft-api-and-libraries.md) — supported API, standard libraries, and rawcodes.
4. [Tooling and tests](tooling-and-tests.md) — CLI, VS Code, project configuration, builds, and validation.
5. [Language design proposals](language-design-proposals.md) — Lua capabilities not yet modeled by JASS# and candidates for future releases.

## Project principles

- **Lua is the only compilation target.** JASS# does not generate vJASS or legacy JASS.
- **Static analysis before code generation.** Types, calls, overloads, inheritance, and symbol collisions are checked by the compiler.
- **Warcraft API without routine raw Lua injections.** Typed declarations and standard libraries cover common use cases.
- **Raw Lua is a controlled escape hatch.** It is intended for rare cases not yet represented by the language or its libraries.
- **One version source.** Compiler and extension versions are derived from the root Version.props file.

## Detailed references

- [Warcraft III static data](../../warcraft-static-data.en.md)
- [Warcraft III 3.0.0](../../warcraft-3-0-0.md) and [3.0.1](../../warcraft-3-0-1.md).
- [Classes and interfaces](../../classes-and-interfaces.md).
- [Function Hooks](../../function-hooks.md).
- [Collections](../../collections.md).
- [Delegates and callbacks](../../callables.en.md) — Action, Func, typed lambdas, and current limitations.
- [Strings](../../strings.md), [math and operators](../../operators-and-math.md), and [geometry](../../geometry.md).
- [Timers](../../timers.md), [groups](../../groups.md), and [abilities](../../abilities.md).
- [Frame API](../../frames.md), [colors](../../colors.md), and [inventory/talents](../../inventory-rpg.md).
