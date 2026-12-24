# Generic classes

In the 0.3.0 preview a class can take one or more type parameters. The compiler checks constructor arguments, fields, properties, events and instance methods. All constructions of the same class share one Lua implementation.

~~~csharp
public class Pair<TKey, TValue>
{
    public TKey Key { get; }
    public TValue Value { get; }

    public Pair(TKey key, TValue item)
    {
        Key = key;
        Value = item;
    }
}
~~~

Create a pair and subscribe to a signal inside a method. Import `using Events;` and `using Results;` at the top of the namespace.

~~~csharp
var channel = new Signal<Pair<string, Result<int>>>();
Action<Pair<string, Result<int>>> show = pair =>
{
    int reading = pair.Value.ValueOr(-1);
    Print($"{pair.Key} = {reading}");
};
channel.Subscribe(show);
channel.Emit(new Pair<string, Result<int>>("Room", new Result<int>(20, "")));
channel.Unsubscribe(show);
~~~

This prints `Room = 20`. The type of `pair.Key` is `string` and the type of `pair.Value` is `Result<int>`. Calling `pair.Value.ValueOr(false)` produces a compile-time error.

## Standard library

| Import | Class | Behavior |
| --- | --- | --- |
| `Events` | `Signal<T>` | `Emit(item)` synchronously invokes the `Raised` event. `Subscribe` and `Unsubscribe` share the same handler list as `+=` and `-=`. |
| `Bindings` | `ObservableValue<T>` | Pass the initial value to the constructor. Assigning `Value` raises `Changed(previous, current)` only when the value changes. Comparison uses Lua equality. |
| `Results` | `Result<T>` | Pass a value and an error string. An empty or `null` error sets `IsSuccess` to `true`. On success `ValueOr(fallback)` preserves the original value, including `false` and `0`. |
| `Pooling` | `Pool<T>` | `Rent()` takes the most recently returned item or invokes the factory. `Count` reports idle items. `Clear()` releases references to them. |

### Object pooling

The [sample](../../../samples/generics/src/Generics.w3js) defines a `Reading` class with a numeric `Number` property.

~~~csharp
var pool = new Pool<Reading>(32, () => new Reading());
var sample = pool.Rent();
sample.Number = 0;
bool stored = pool.Return(sample);
~~~

Reset the item and detach listeners before returning it. Stop using the item after returning it. Capacity limits idle entries. `Return` returns `false` for `null`, an already stored item or a full pool. The pool does not track provenance or call `Dispose()`. Warcraft III resources require explicit cleanup.

## Current scope

Supply type arguments explicitly on construction. `Pair<int, int>` and `Pair<int, float>` are incompatible. To construct a value of a type parameter, supply a `Func<T>` factory instead of `new T()`. Initialize fields of type `T` explicitly because their default in Lua is `nil`. Generic methods, generic interfaces, constructed base classes, `where` constraints and static methods on generic classes are unsupported.

## Running without Warcraft III

Run both commands from the repository root with .NET 11 and Lua 5.3.

~~~sh
dotnet run --project src/JassSharp.Compiler -- map --project samples/generics
lua5.3 samples/generics/run.lua
~~~
