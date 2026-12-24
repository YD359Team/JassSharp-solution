# Classes and interfaces

JASS# supports single class inheritance and multiple interface inheritance/implementation.

## Class inheritance

Use C#-style base lists. The base class, if present, must be the first entry:

```csharp
class Entity
{
    public int Id;

    Entity()
    {
        Id = 10;
    }

    public int GetId()
    {
        return Id;
    }
}

class UnitEntity : Entity
{
    public void Update()
    {
        Id = Id + 1;
    }
}
```

A class may inherit from one class. Base fields and instance/static methods are visible through derived types, and a derived instance is assignable to a variable or parameter of its base type.

Lua generation uses metatable inheritance. Each class has an `__index` table; the class table itself delegates missing members to its base class. Constructors are emitted as `Class.__init(self, ...)` and `Class.new(...)`. Base initialization is invoked before derived field initialization and constructor body execution.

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

## Interfaces

Interfaces declare method signatures only:

```csharp
interface IEntity
{
    int GetId();
}

interface IUpdatable : IEntity
{
    void Update(float deltaTime);
}

class UnitEntity : IUpdatable
{
    public int GetId()
    {
        return 10;
    }

    public void Update(float deltaTime)
    {
        // Update state
    }
}
```

A class may implement multiple interfaces and may combine one base class with multiple interfaces:

```csharp
class UnitEntity : Entity, IUpdatable, IDisposableLike
{
    // Required methods may be implemented here or inherited from Entity.
}
```

The checker verifies:
- Every referenced base class/interface exists.
- A class has at most one base class, and it appears first in the base list.
- Class and interface inheritance graphs are acyclic.
- Every required interface method is implemented by the class or a base class.
- Implementations are instance methods with matching return and parameter types.
- Inherited interfaces may form a diamond, but two inherited declarations with the same method name must have identical signatures; conflicting contracts are rejected.
- Overrides preserve return type, parameter types and static/instance kind. New parameter lists introduce overloads.
- Interface methods are callable through variables typed as the interface.
- Interface types cannot be instantiated with `new`.

Interfaces are compile-time contracts. They do not generate Lua tables or runtime interface objects. A variable typed as an interface contains the implementing class instance; calls are emitted as ordinary Lua instance calls.

## Instance properties and events in 0.3.0

Interfaces can require properties and events. A property implementation must match its declared type and provide every required accessor. A field or a private setter cannot satisfy a writable property contract. Events require a matching void delegate. Clients can subscribe and unsubscribe through the interface.

See [property examples](wiki/en/language-reference.md#properties) and [event bindings](wiki/en/events.md).

## Current limitations

- No multiple class inheritance.
- No default interface method bodies, generic interfaces or explicit interface implementation.
- No `abstract`, `virtual`, `override` or `sealed` modifiers yet.
- Overload sets are limited to class members. Free functions and interface contracts still require distinct names.
- Access modifiers are parsed for existing syntax compatibility but are not yet enforced as a complete C# accessibility model.

These are deliberate boundaries of the current implementation, not claims of full C# language compatibility.
