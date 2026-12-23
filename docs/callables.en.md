# Delegates and callbacks

JASS# supports typed callbacks through the built-in \`Action\` and \`Func\` types. They compile to ordinary Lua functions; no separate delegate runtime object is created.

## Action

\`Action\` represents a callback with no parameters and no return value. \`Action<T1, ...>\` accepts one to sixteen parameters and returns \`void\`.

~~~csharp
Action<unit> onUnit = (unit target) =>
{
    Print(GetUnitName(target));
};

onUnit(myUnit);
~~~

Callbacks can be passed to regular functions:

~~~csharp
void VisitUnit(Action<unit> callback)
{
    callback(GetEnumUnit());
}

VisitUnit((unit target) =>
{
    Print(GetUnitName(target));
});
~~~

## Func

\`Func<TResult>\` describes a parameterless function with a return value. \`Func<T1, ..., TResult>\` describes a function with one or more parameters and a return value. The last type argument is the result type.

~~~csharp
Func<int, int> increment = (int value) =>
{
    return value + 1;
};

int next = increment(41);

Func<int> getValue = () =>
{
    return 42;
};
int value = getValue();

Action<int> onDamage = ApplyDamage;
Action<int> reset = Unit.Reset;
Action<int> bound = unit.ApplyDamage;
~~~

Lambda parameter count and types are checked against the expected callback type. Return statements inside the lambda are checked as well. Global functions and methods can also be passed as method groups without an explicit lambda:

## 0.3.0 preview

[Events and observable collections](wiki/en/events.md)

In either project mode, an `Action`, `Func` or named delegate supplies the lambda parameter types. Use a call or a block for an action. For a function, use an expression or a block that returns a value.

~~~csharp
Func<int, int> twice = x => x * 2;
Func<int, int, int> sum = (a, b) => a + b;
Action<int> log = value => Print(value);
~~~

Omit all parameter types or specify every type. A single inferred parameter can omit parentheses. The declaration `var f = x => x + 1;` has no target signature. Declare `Func<int, int>` instead of `var`.

## Current implementation limits

- Version 0.2.0 requires explicit parameter types and a block body.
- \`var\` does not infer the delegate type from a lambda itself; declare \`Action<T>\` or \`Func<T, TResult>\` explicitly. The result type of an invocation on a typed \`Func\` or named-delegate variable is inferred.
- \`Action\` and \`Func\` support up to 16 parameters. \`Func<TResult>\` is the parameterless \`Func\` form; other forms use the last type argument as the result type.
- User-defined `delegate` declarations provide named callback signatures and work with lambdas, global functions, and method groups. Example: `delegate int DamageCalculator(unit target, int amount);`. Delegate types are erased during code generation; no runtime object is created. The compiler still retains their signatures for call checking and result-type inference.
- Method groups support global functions, static methods, instance methods, and interface methods; an instance method is bound to its receiver through a closure.
- A lambda can be passed to a Warcraft native \`code\` parameter as a void callback. Native \`code\` has no signature metadata, so its parameter list cannot be validated strictly.

## Dictionary foreach

\`Dictionary<TKey, TValue>\` already supports \`foreach\`. A \`var\` iteration variable is inferred as \`KeyValuePair<TKey, TValue>\`:

~~~csharp
Dictionary<int, string> names = new Dictionary<int, string>();
names.Add(1, "Footman");

foreach (var pair in names)
{
    Print(pair.Key, pair.Value);
}
~~~

You can also declare \`KeyValuePair<TKey, TValue>\` explicitly. \`Key\` and \`Value\` are read-only. Iteration order is unspecified. Lua code generation uses \`pairs()\` over the dictionary's internal table.


## Warcraft callback contracts

For native functions that accept Warcraft `code`, the compiler validates known callback signatures:

- `Condition` and `Filter` require a parameterless function returning `bool`.
- `TriggerAddAction`, `TimerStart`, `ForGroup`, `ForForce`, `EnumDestructablesInRect`, and `EnumItemsInRect` require a parameterless function returning `void`.

A compatible method group, lambda, or named-delegate variable can be passed. A raw Warcraft `code` variable remains pass-through compatible because its signature is unavailable to the compiler.
