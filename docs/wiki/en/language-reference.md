# Language reference

JASS# uses C#-style syntax but is not a full implementation of C#. Language semantics and generated code target the Warcraft III Lua runtime and standalone Lua backend.

## Namespaces and imports

Each source file belongs to a namespace:

~~~csharp
namespace MyMap
{
    using Warcraft3;

    void OnInit()
    {
    }
}
~~~

The using directive imports source namespaces and the Warcraft3 module. Calls can be resolved by simple or qualified names. Conflicts between imported types and functions are diagnosed before code generation.

## Types and variables

Primitive types are int, float, bool, string, and void, plus Warcraft handle types such as unit, player, timer, effect, and trigger.

~~~csharp
int count = 10;
float speed = 270.0;
bool active = true;
string title = "JASS#";
var inferred = count;
~~~

The var keyword infers a type from its initializer. This is static type inference, not dynamic typing.

Arrays use the T[] syntax; jagged arrays T[][] are supported. JASS# source indices are zero-based, and the Lua backend adjusts indices for Lua tables.

## Functions and methods

~~~csharp
int Add(int left, int right)
{
    return left + right;
}

int Multiply(int left, int right) => left * right;
~~~

The language supports free functions, instance methods, static methods, constructors, and expression-bodied methods. User-defined operators can be overloaded.

## The nameof operator

`nameof` returns the name of a validated symbol as a string literal at compile time. It supports variable, function, and type names, as well as member access to fields and methods. Arbitrary expressions and unknown members are rejected. No runtime reflection is used.

~~~csharp
string typeName = nameof(Unit);
string methodName = nameof(Unit.TakeDamage);
string fieldName = nameof(unit.Life);
~~~

## Extension methods

In 0.3.0 you can add an operation to an existing type. Declare a static method in a non-generic class and put `this` before the first parameter type.

~~~csharp
namespace Movement
{
    using Math;
    using BitFlags;

    public class Permissions
    {
        public static bool CanAct(this int flags) => flags.HasAnyFlag(2 | 4);
    }

    public constexpr int Silenced = 7.WithoutFlags(4);
    public bool CanFight(int flags) => flags.CanAct();
    public float Angle(float degrees) => degrees.Clamp(0.0, 360.0).DegToRad();
}
~~~

Both `flags.CanAct()` and `Permissions.CanAct(flags)` emit the same direct call to a static Lua function. The receiver is evaluated once. Its metatable remains untouched. The example computes `Silenced` at build time as `3`.

- Extensions are visible in their own namespace and through an explicit `using` in the calling file. Transitive imports do not expose them.
- Ordinary methods, built-in collection operations and Warcraft III members take priority. Overload resolution uses the receiver and argument types. Qualify the call with the class name if two extensions match equally well.
- Import `Math` for `Clamp`, `Lerp`, `DegToRad` and `RadToDeg`. All four support `constexpr`. All `BitFlags` operations support `constexpr`.
- The VS Code snippet `extmethod` creates a declaration inside a class. Signature help omits the receiver when calling through a value.

Run the [standalone example](../../../samples/extensions/src/Effects.w3js) from the repository root

~~~sh
dotnet run --project src/JassSharp.Compiler -- map --project samples/extensions
lua5.3 samples/extensions/run.lua
~~~

## readonly struct

In 0.3.0 both `headless` and `wc3` support readonly structs. The short form creates a constructor and read-only properties. Use the `rostruct` snippet in VS Code to insert it.

```csharp
namespace Grid
{
    public readonly struct Point(int X, int Y);

    public int SquaredDistance(int dx, int dy)
    {
        var p = new Point(dx, dy);
        return p.X * p.X + p.Y * p.Y;
    }

    public bool Same() => new Point(2, 3) == new Point(2, 3);
}
```

In `SquaredDistance` the compiler replaces the temporary point with two Lua locals. Arguments are evaluated once in source order, even when a component goes unused. This optimization covers simple constructors that copy arguments to fields and straight-line code that reads those fields. Passing or returning the entire point, capturing it in a closure or running extra constructor logic retains the Lua table.

- A full declaration can include fields, a constructor, computed properties and methods. See [Damage](../../../samples/structs/src/Tiles.w3js) for input validation. Only the constructor can assign stored fields on its own instance.
- Operators `==` and `!=` compare stored fields of the same struct type and skip computed getters. Reference fields still point to the original objects. JASS# enforces read-only access. External Lua code can mutate a materialized table.
- Local variables require an initializer. A struct cannot be `null`. Structs can implement interfaces. Class inheritance and generic structs are currently unsupported.
- Use a cell ID as a `Dictionary` key. Lua distinguishes table keys by identity, so the compiler rejects `Dictionary<Point, int>`.

## constexpr

In 0.3.0, both `headless` and `wc3` support `constexpr`. A value with this modifier must be known at build time. On a function, the modifier allows the compiler to evaluate calls with known arguments. The same formula can handle map settings and live game data.

~~~csharp
namespace Rules
{
    using Math;

    public constexpr int TicksPerSecond = 32;
    public constexpr int Ticks(int seconds) => seconds * TicksPerSecond;
    public constexpr int Cooldown = Ticks(3);
    public constexpr float HalfTurn = Math.DegToRad(180.0);

    public int ReadyAt(int now) => now + Cooldown;
    public int BuffTicks(int seconds) => Ticks(seconds);
    public int GracePeriod()
    {
        constexpr var duration = Ticks(2);
        return duration;
    }
}
~~~

The compiler substitutes `96` in `ReadyAt` and emits `return 64` in `GracePeriod`. Neither value needs a Lua variable. `BuffTicks` still calls `Ticks(seconds)`. Lua hosts and delegates can call the function as usual.

- Use explicit types at namespace scope. Local declarations also support `constexpr var`. Reassignment is an error.
- Write a free function or static method with an expression body or a block containing `if`, `else` and `return`. Each path must return a value, possibly through a shared final `return`. The compiler checks both branches for purity and evaluates only the selected branch. Loops and mutation inside the function are currently unsupported. Supported inputs include `int`, `float`, `bool` and `string`, arithmetic, bit masks, comparisons, logical operators, string concatenation, rawcodes and `nameof`. Qualify other static methods with their class names. Overloaded static `constexpr` methods and generic classes are currently unsupported.
- Compile-time expressions cannot invoke Lua, read mutable state or call game functions. Recursion, hooks and `[Trace]` are disallowed. Required evaluation reports cycles, division by zero and integer overflow. Use `1.0 / 2` for a fractional result instead of `1 / 2`.
- Evaluation is bounded by 4096 steps and a depth of 64. A regular call can remain in Lua when arguments are dynamic or evaluation fails. Assign the result to a `constexpr` value to require evaluation.

The `Math` module supports compile-time calls to `Math.Pi()`, `Math.DegToRad`, `Math.RadToDeg`, `Math.Lerp`, `Math.Min`, `Math.Max`, `Math.Clamp`, `Math.Abs` and `Math.InverseLerp`. For example, `Math.InverseLerp(2.0, 2.0, 9.0)` returns `0.0` immediately. The division by zero on the other path is never evaluated. VS Code includes the `constexpr` and `constexprfn` snippets.

Run the [durations, angles and bit masks sample](../../../samples/constexpr/src/Rules.w3js) from the repository root

~~~sh
dotnet run --project src/JassSharp.Compiler -- map --project samples/constexpr
lua5.3 samples/constexpr/run.lua
~~~

## Arithmetic inlining

~~~csharp
[Inline] int Square(int x) => x * x;
int DistanceSquared(int dx, int dy) => Square(dx) + Square(dy);
~~~

In either mode, `[Inline]` lets the compiler expand calls to free functions in the same module. Parameters and the result must be `int` or `float`. The body must return a single expression made of parameters, numeric literals and the operators `+`, `-`, `*`, `/` or `%`. The compiler limits expansion to 15 expression nodes to bound code growth.

For numeric locals and literals, the body of `DistanceSquared` becomes `return ((dx * dx) + (dy * dy))`. Lua hosts and delegates can still call `Square`. The compiler keeps `Square(Next())` as a call so that `Next()` runs once. It also preserves calls when `[Trace]` is present or the return value is discarded.

## Delegates and callbacks

**0.3.0.** In either project mode, an `Action`, `Func` or named delegate supplies the lambda parameter types. Use a call or a block for an action. For a function, use an expression or a block that returns a value.

~~~csharp
Func<int, int> twice = x => x * 2;
Func<int, int, int> sum = (a, b) => a + b;
Action<int> log = value => Print(value);
~~~

Omit all parameter types or specify every type. A single inferred parameter can omit parentheses. The declaration `var f = x => x + 1;` has no target signature. Declare `Func<int, int>` instead of `var`.

The [sensor example](../../../samples/telemetry/src/Telemetry.w3js) runs in `headless` mode. A [standalone Lua script](../../../samples/telemetry/run.lua) supplies readings and receives alerts. Run from the repository root with the .NET 11 SDK and Lua 5.3. No Warcraft III installation, MPQ tools or game APIs are required.

~~~sh
dotnet run --project src/JassSharp.Compiler -- map --project samples/telemetry
lua5.3 samples/telemetry/run.lua
~~~

At a threshold of 75, the readings 70, 75, 80, 90, 75, 78 trigger alerts at 80 and 78. The second sensor uses Lua functions for both callbacks.

For 0.2.0, use the explicit block form.

~~~csharp
Action<unit> onUnit = (unit target) =>
{
    Print(GetUnitName(target));
};

Func<int, int> increment = (int value) =>
{
    return value + 1;
};
~~~

A callback can be invoked like a function and passed to another function. The compiler checks lambda parameter count and types, as well as Func return types. User-defined `delegate` declarations are supported, for example `delegate void UnitAction(unit target);`. These declarations provide a compile-time callback signature and do not create a separate runtime object. Lambdas and method groups are checked against the declared signature.

See [Delegates and callbacks](../../callables.en.md) for details and limitations.

## Classes and interfaces

Fields, methods, constructors, single class inheritance, and multiple interface inheritance/implementation are supported. The compiler validates implemented contracts.

~~~csharp
public interface IDamageable
{
    void TakeDamage(float amount);
}

public class UnitController : IDamageable
{
    public void TakeDamage(float amount)
    {
        // Apply damage.
    }
}
~~~

### Overloads and constructor chains in 0.3.0

~~~csharp
public class Counter
{
    public int Value { get; set; }
    public Counter(int initial) { Value = initial; }
    public int Add(int n) => Value + n;
}

public class Meter : Counter
{
    public Meter() : this(10) { }
    public Meter(int initial) : base(initial) { }
    public float Add(float n) => Value + n + 0.5;
}
~~~

For a `Meter` variable, `meter.Add(1)` calls the inherited integer method. `meter.Add(1.0)` calls the float overload. The compiler prefers exact matches to compatible conversions. If no signature wins across all arguments, the call is an error. For example, `null` alone cannot distinguish two equally applicable reference types.

A constructor may forward to another constructor with `this(...)` or initialize its base with `base(...)`. Omitting the initializer in a derived class requires a parameterless base constructor. Cycles are errors. The chain shares one instance. Base initialization runs first, then the derived fields and events are initialized once, then the constructor bodies finish from the inside out.

Overloading applies to class constructors, instance methods and static methods. Changing only the return type is insufficient. VS Code lists signatures from the current file. Lua calls a statically selected method name through ordinary member lookup, without runtime argument checks or a dispatch table for overloads. Class construction still allocates a Lua table.

See [Classes and interfaces](../../classes-and-interfaces.md).

## Properties

JASS# 0.3.0 supports instance properties in both modes. An auto-property stores its value on each instance. Use an expression or a `get` block to compute a result. In a `set` block, `value` holds the incoming value.

~~~csharp
public interface IStats
{
    int Health { get; set; }
}

public class Hero : IStats
{
    public event Action<string> PropertyChanged;
    public string Name { get; set; }
    public int Changes { get; private set; }
    public bool Alive => Health > 0;
    private int _health;

    public int Health
    {
        get => _health;
        set
        {
            if (_health == value) return;
            _health = value;
            Changes++;
            PropertyChanged(nameof(Health));
        }
    }
}
~~~

Assigning `hero.Health = 20` increments the counter and raises an event only when health changes. A compound assignment such as `hero.Health += 5` reads and writes the property. A function returning the receiver runs once.

- An auto-property with `{ get; }` allows assignment only to the current instance inside the declaring constructor. Computed properties without setters are read-only.
- `private set` restricts writes to the declaring class. An interface requiring `get; set;` needs a matching property with an accessible setter. A field cannot satisfy a property contract.
- Numeric auto-properties default to zero, `bool` to `false` and `string` to the empty string. Each instance gets its own arrays. Object references start as `null`.
- The JASS# compiler enforces write restrictions. Lua code has direct access to auto-property storage. Custom accessors also run on access from Lua.
- Both accessors must be automatic or both must supply bodies. Expression forms include `get => expression;` and `set => _field = value;`. Static and write-only properties are unsupported.

The VS Code snippet `propnotify` expects the class to declare the `PropertyChanged` event. In the [standalone example](../../../samples/telemetry/src/Telemetry.w3js) this event updates a [binding](events.md).

## Object initializers

In `headless` and `wc3` you can set fields and properties when creating a class instance. The [Heroes sample](../../../samples/initializers/src/Heroes.w3js) defines the types in this example.

~~~csharp
var scout = new Hero(7)
{
    Name = "Scout",
    MaxHealth = 120,
    Health = 150,
    MainHand = new Weapon { Damage = 18, Scale = n => n * 2 },
};
~~~

The constructor `Hero(7)` runs first. Each expression is evaluated once and assigned immediately, in source order. The `Health` setter caps the value at `120` because `MaxHealth` has already been set. Changing the order can change the result.

For a parameterless constructor, use `new Weapon()` or omit the parentheses before the initializer. A trailing comma is optional. Initializers can be nested, passed as arguments or returned from functions.

The compiler checks types and write access, including inherited properties. Duplicate names, events, static fields and properties without setters are rejected. Only the declaring class can write a property with `private set`.

## Destructors

~~~csharp
public class TemporaryEffect
{
    ~TemporaryEffect()
    {
        // Explicit cleanup.
    }
}
~~~

A destructor is compiled into a Dispose() method. It is not a CLR finalizer and is not called automatically by the garbage collector. Resource cleanup must be explicit.

## Conditions and loops

The language supports if/else, while, do while, for, foreach, break, continue, and return.

~~~csharp
for (int i = 0; i < 10; i++)
{
    if (i == 5)
        continue;

    Print(i);
}
~~~

The foreach construct supports arrays, Warcraft group values, List<T>, ObservableCollection<T>, Queue<T>, Stack<T>, and Dictionary<TKey, TValue>. For a Dictionary, var infers KeyValuePair<TKey, TValue>; the pair exposes read-only Key and Value properties. Dictionary iteration uses Lua pairs(), so element order is not guaranteed.

## Target-typed new()

Omit the type after `new` when the surrounding expression supplies it. For example, `Gear bow = new("Bow") { Power = 8 };` calls the `Gear(string)` constructor. This works in assignments, returns, call arguments, properties and collection elements. The compiler resolves the type at build time.

In `var bow = new();` neither side supplies a type. Specify it on the left or after `new`. If several overloads accept different possible construction targets, write the type explicitly after `new`.

## Collection initializers

Inside a function, write a collection as `[1, 2]` or `{ 1, 2 }`. The compiler takes the type from context. Empty brackets create an empty collection, for example `List<int> ids = [];`. With `var`, supply the type on the right, as in `var ids = new List<int> { 1, 2 };`.

~~~csharp
int[] rolls = [1, 2];
List<int[]> waves = [rolls, [7, 8]];
rolls = [9, 10];
Queue<int> turns = [waves[0][0], waves[0][1]];
Stack<int> undo = [7, rolls[0]];
ObservableCollection<int> history = [turns.Dequeue(), undo.Pop()];
Dictionary<string, int> stats = [ ["speed"] = 2, ["speed"] = 5 ];
~~~

Reassigning `rolls` leaves the original array in `waves[0]`. The queue yields `1`, the stack yields `9` and `stats["speed"]` ends up as `5`. For duplicate detection use a pair such as `{ "speed", 2 }` inside the dictionary.

The [loadout example](../../../samples/collections/src/Loadout.w3js) defines a `Gear` class that accepts an item name. The following declarations belong inside a function.

~~~csharp
int[] levels = { 1, 2, 3 };
List<Gear> items = new() { new("Bow") { Power = 8 }, new("Knife") { Power = 3 } };
Queue<int> turns = new() { 2, 4, 6 };
Stack<int> undo = { 1, 3, 5 };
ObservableCollection<int> history = new() { turns.Dequeue(), undo.Pop() };
Dictionary<string, int> bonuses = new()
{
    { "speed", 2 },
    ["speed"] = 5,
    ["range"] = 1
};
~~~

- A typed local collection declaration can use braces directly after `=`. With `var`, spell out the type, as in `var levels = new int[] { 1, 2, 3 };`.
- Elements are evaluated once in source order. A queue uses `Enqueue`, a stack uses `Push` and an observable collection uses `Add`. In this example, `history` contains `2` and `5`.
- A dictionary entry `{ key, value }` uses `Add`. Duplicate keys raise a runtime error. An entry `[key] = value` inserts or replaces the value. The dictionary ends up with two keys and `bonuses["speed"]` equals `5`.
- Keys cannot be `null`. Use an indexer entry to store a null dictionary value. For sequences with null slots, use `List<T>`. Raw arrays rely on Lua's length operator, which is unreliable for sparse tables.

## Collections

Built-in generic collections:

- [ObservableCollection<T>](events.md) — `CollectionChanged`, `CollectionChange<T>`.
- List<T> — sequence.
- Queue<T> — FIFO queue.
- Stack<T> — LIFO stack.
- Dictionary<TKey, TValue> — key/value dictionary.
- KeyValuePair<TKey, TValue> — key/value pair used when iterating a Dictionary.

See [built-in collections](../../collections.md) and [user-defined generic classes](generics.md).

## Operators and numbers

Arithmetic, comparison, logical, and bitwise operators are available, along with user-defined operator overloads, hexadecimal literals, and compound bitwise assignments.

JASS# uses 32-bit int semantics. The Lua backend emits Lua 5.3 operators; JASS# XOR ^ is translated to Lua ~.

See [Operators and math](../../operators-and-math.md).

## Strings and interpolation

The language supports regular strings, multiline raw strings, and interpolation. The Strings library provides UTF-8-aware operations.

See [Strings](../../strings.md).

## Rawcodes and FourCC

Rawcode literal:

~~~csharp
int footmanId = 'hfoo';
~~~

Named constants for standard objects:

~~~csharp
int footmanId = Warcraft3.Units.Footman;
int paladinId = Warcraft3.Units.Paladin;
int bloodlustId = Warcraft3.Abilities.Bloodlust;
~~~

A string literal passed to FourCC is folded by the compiler into an integer ID:

~~~csharp
int footmanId = FourCC("hfoo");
~~~

For a dynamic argument, the call remains a runtime call:

~~~csharp
string rawcode = GetConfiguredRawcode();
int objectId = FourCC(rawcode);
~~~

The compiler folds only literals containing exactly four ASCII characters. Other forms are left unchanged. The built-in catalogs contain the original limited rawcode set, not a complete map Object Data database.

See [Warcraft III static data](../../warcraft-static-data.en.md).

## Function Hooks

Hooks wrap global functions and Warcraft native functions. A hook can call original(...) to delegate to the next handler or the original implementation. Registration order is deterministic; finalization happens after all modules have registered their hooks.

See [Function Hooks](../../function-hooks.md).

## Lua interop

Lua.Raw is available for exceptional cases:

~~~csharp
Lua.Raw("""
    -- Lua code
    local value = 42
""");
~~~

Lua.Raw is a standalone statement, not an expression. It cannot be used as an argument or assigned to a variable. Prefer typed APIs and standard libraries: raw code bypasses JASS# semantic validation.

See [Lua interop](../../lua-interop.md).

## Limitations

JASS# is not a complete copy of C# or Lua. A Lua construct missing from the language cannot automatically be inserted safely: new capabilities must fit the type system, code generator, and Warcraft runtime. vJASS/JASS code generation is not supported.
