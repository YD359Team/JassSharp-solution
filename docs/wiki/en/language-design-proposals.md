# Language evolution proposals: Lua capabilities

This document is a discussion baseline, not an approved specification. The goal is to reduce the need for Lua.Raw while preserving static typing and predictable code generation.

The comparison targets Lua 5.3 specifically: this is the version used by JASS# runtime tests and the Warcraft III target environment. See the [official Lua 5.3 reference manual](https://www.lua.org/manual/5.3/).

## What JASS# already provides

- Functions, methods, static methods, classes, and interfaces.
- Lambda expressions with explicitly typed parameters and block bodies.
- Built-in callable types Action and Func: lambda arity and parameter-type checks, Func return-type checks, callback-variable invocation, and callback passing.
- Closures at the generated Lua level: Lua functions can capture local values.
- Operator overloading, arrays, and built-in generic collections.
- foreach for arrays, Warcraft group values, List<T>, Queue<T>, Stack<T>, and Dictionary<TKey, TValue>; dictionary iteration exposes KeyValuePair<TKey, TValue>.
- Function Hooks and original(...) calls.
- Lua.Raw as an escape hatch for arbitrary Lua statements.

Named delegates and method groups are supported. See [supported callback scenarios](../../callables.en.md).

## Lua 5.3 capabilities not yet modeled by JASS#

| Lua 5.3 capability | Current JASS# state | Possible support |
|---|---|---|
| Functions as values | Action, Func, delegates and typed lambdas | Contextual lambda parameter inference |
| Varargs (...) | No syntax | params T[] or a dedicated vararg parameter with constraints |
| Multiple return values | Not supported | Tuple/record or restricted multi-return |
| Table constructors | No general literal | Array and dictionary initializers |
| local function | No nested function declarations | Local functions with lexical scope |
| pairs/ipairs | foreach supports arrays, groups, and standard collections | A foreach protocol for user-defined types (if generics/interfaces are added) |
| pcall/xpcall | No language-level try/catch | try/catch/finally with defined Lua-error semantics |
| Coroutines | Not supported | Managed cooperative model integrated with timers/event loop |
| Metatables | Used internally by class and collection codegen | Do not expose arbitrary metatable mutation as a core language feature |
| Dynamic load/debug/io/os | Not supported | Keep outside the standard Warcraft project language |

## Proposed priorities

### P0 — contextual lambda parameter inference

Explore parameter inference when the delegate signature is known and diagnostics for ambiguous overloads.

### P1 — initializers and data ergonomics

Dictionary foreach is already implemented. The next natural collection feature is compact initializers:

~~~csharp
int[] levels = { 1, 2, 3 };

Dictionary<int, string> names =
{
    { 0, "Human" },
    { 1, "Orc" }
};
~~~

The syntax must be aligned across the parser, type checker, and Lua code generator. Duplicate-key and null behavior must be defined separately.

### P2 — local functions, varargs, and expression ergonomics

Candidates:

- Local functions with lexical scope.
- Expression-bodied lambdas.
- params T[] for variable-arity functions.
- Null-coalescing and null-conditional operators.
- switch with basic pattern matching.

Each feature must be implemented consistently across parser, AST, checker, codegen, formatter, and VS Code grammar.

### P3 — error handling and cooperative tasks

Lua provides pcall/xpcall and coroutines, but they should not be copied literally.

For try/catch/finally, define which errors can be caught, how error messages propagate, and whether finally is guaranteed to run after early return. Also distinguish language/library errors from Warcraft native API failures.

For coroutines, use a managed model: Warcraft III is an event-driven game environment, not a multithreaded platform. A controlled scheduler built on timer/event APIs is more practical than promising arbitrary async/await.

## Lua features that should not be copied

- Arbitrary dynamic load/loadfile in Warcraft projects.
- Unrestricted access to the debug API.
- Arbitrary mutation of language-object metatables.
- Untyped dynamic tables instead of typed structures.
- IO/OS APIs unrelated to the game environment.

JASS# should provide stronger guarantees than Lua. Lua is the target runtime, not a mandatory model for the source language.

## Decisions to discuss

1. Should lambdas be target-typed, and should var infer callable types?
2. Should try/catch be a language construct, or should errors be handled through a separate library?
3. Do we need a coroutine scheduler on top of Warcraft timers, or should asynchronous behavior remain event-driven for now?
