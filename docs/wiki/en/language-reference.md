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

Parameterized base constructors are not automatically invoked from derived constructors. A base class must currently provide a parameterless constructor.

See [Classes and interfaces](../../classes-and-interfaces.md).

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

The foreach construct supports arrays and Warcraft group values. For group, it uses the Warcraft ForGroup/GetEnumUnit() mechanism.

## Collections

Built-in generic collections:

- List<T> — sequence.
- Queue<T> — FIFO queue.
- Stack<T> — LIFO stack.
- Dictionary<TKey, TValue> — key/value dictionary.
- KeyValuePair<TKey, TValue> — key/value pair.

These are built-in compiler and standard-library implementations; user-defined generic classes are not currently supported. See [Collections](../../collections.md).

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
int footmanId = J.Units.Footman;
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

The compiler folds only literals containing exactly four ASCII characters. Other forms are left unchanged.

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
