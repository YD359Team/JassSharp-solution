# Language evolution proposals: Lua capabilities

This document is a discussion baseline, not an approved specification. The goal is to reduce the need for Lua.Raw while preserving static typing and predictable code generation.

The comparison targets Lua 5.3 specifically: this is the version used by JASS# runtime tests and the Warcraft III target environment. See the [official Lua 5.3 reference manual](https://www.lua.org/manual/5.3/).

## What JASS# already provides

- Functions, methods, static methods, classes, and interfaces.
- Lambda expressions with explicitly typed parameters and block bodies.
- Closures at the generated Lua level: Lua functions can capture local values.
- Operator overloading, arrays, and built-in generic collections.
- Function Hooks and original(...) calls.
- Lua.Raw as an escape hatch for arbitrary Lua statements.

The main limitation of current lambdas is not missing function syntax. It is the absence of a complete function type and callback-signature validation model. The AST and code generator understand LambdaExpr, but the checker does not have a complete delegate/function type system.

## Lua 5.3 capabilities not yet modeled by JASS#

| Lua 5.3 capability | Current JASS# state | Possible support |
|---|---|---|
| Functions as values and closures | Lambdas exist; function typing is incomplete | Delegate/function types, method groups, callback validation |
| Varargs (...) | No syntax | params T[] or a dedicated vararg parameter |
| Multiple return values | Not supported | Tuple/record or restricted multi-return |
| Table constructors | No general literal | Array and dictionary initializers |
| local function | No nested function declarations | Local functions with lexical scope |
| pairs/ipairs | foreach is limited to arrays and Warcraft groups | foreach for Dictionary and KeyValuePair |
| pcall/xpcall | No language-level try/catch | try/catch/finally with defined Lua-error semantics |
| Coroutines | Not supported | Managed cooperative model integrated with timers/event loop |
| Metatables | Used internally by class codegen | Do not expose arbitrary metatable mutation as a core language feature |
| Dynamic load/debug/io/os | Not supported | Keep outside the standard Warcraft project language |

## Proposed priorities

### P0 — typed functions and callbacks

Add a complete callable type system:

~~~csharp
delegate void UnitCallback(unit target);

void VisitUnits(group units, UnitCallback callback)
{
    // Invoke callback for each unit.
}

VisitUnits(myGroup, (unit target) =>
{
    Print(GetUnitName(target));
});
~~~

This illustrates the desired model; it is not current JASS# syntax.

Required capabilities:

- Declare delegate types with parameters and a return type.
- Assign a lambda to a delegate-typed variable.
- Pass callbacks as arguments and return them from functions.
- Validate callback arity, parameter types, and return type.
- Capture local variables.
- Convert compatible method groups to delegates.
- Interoperate with Warcraft native parameters such as code, boolexpr, conditionfunc, and callback APIs.

This is the most direct way to reduce Lua.Raw usage around Warcraft callbacks.

### P1 — dictionary iteration and initializers

Dictionary already exists, but iteration should be natural:

~~~csharp
Dictionary<int, string> names = new Dictionary<int, string>();
names.Add(0, "Human");

foreach (var pair in names)
{
    Print(pair.Key, pair.Value);
}
~~~

The Lua backend could use pairs(), while the language exposes typed KeyValuePair<TKey, TValue> and deterministic rules for modifying a collection during iteration.

Array and dictionary initializers would also remove repetitive table setup.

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

For try/catch/finally, define which errors can be caught, how error messages propagate, and whether finally is guaranteed to run after early return.

For coroutines, use a managed model: Warcraft III is an event-driven game environment, not a multithreaded platform. A controlled scheduler built on timer/event APIs is more practical than promising arbitrary async/await.

## Lua features that should not be copied

- Arbitrary dynamic load/loadfile in Warcraft projects.
- Unrestricted access to the debug API.
- Arbitrary mutation of language-object metatables.
- Untyped dynamic tables instead of typed structures.
- IO/OS APIs unrelated to the game environment.

JASS# should provide stronger guarantees than Lua. Lua is the target runtime, not a mandatory model for the source language.

## Decisions to discuss

1. Should delegate/function types be the primary language feature for 0.1.1?
2. Are method groups required, or are lambdas sufficient for the first iteration?
3. Should Dictionary foreach be included in 0.1.1?
4. Should try/catch be a language construct, or should errors be handled through a separate library?
5. Do we need a coroutine scheduler on top of Warcraft timers, or should asynchronous behavior remain event-driven for now?
