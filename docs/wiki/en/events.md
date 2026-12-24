# Events and observable collections

0.3.0 preview. Declare an instance event with `Action` or a named delegate returning `void`. Both build modes support the same syntax.

~~~csharp
public delegate void HitHandler(int damage);

public class HitSource
{
    public event HitHandler Hit;
    public void Raise(int damage) { Hit(damage); }
}
~~~
Use `+=` to subscribe and `-=` to unsubscribe. Only the declaring class can raise the event. Raising it without listeners is safe. Reading the event as a value, replacing it with `=` and declaring static events are unsupported.

Handlers run synchronously in subscription order. Each invocation uses its own snapshot. Changes take effect on the next invocation, including nested calls. Removing a duplicate removes the last match. Reference the same receiver and method to unsubscribe a method group. Keep a lambda in a delegate variable if you plan to unsubscribe it.

## ObservableCollection<T>

~~~csharp
var items = new ObservableCollection<int>();
Action<CollectionChange<int>> log = change => Print(change.Kind);
items.CollectionChanged += log;
items.Add(10);
items[^1] = 20;
items.CollectionChanged -= log;
items.Clear();
~~~

The example prints `Add` and `Replace`. The listener has already been removed when `Clear` runs. Notifications describe the completed mutation. The `Kind` field is a string.

| Operation | Kind | Payload |
| --- | --- | --- |
| Add, Insert | Add | Index, NewItem |
| Indexed assignment | Replace | Index, OldItem, NewItem |
| Remove, RemoveAt | Remove | Index, OldItem |
| Move | Move | OldIndex, Index, OldItem, NewItem |
| Clear | Reset | Index and OldIndex are -1 |

Use zero-based indices, `Count`, `IndexOf`, `foreach` and `^1`. Removing a missing value returns `false`. Neither a failed removal nor a move to the same index sends a notification. An invalid index raises a Lua error before mutation. Handlers may trigger nested notifications, so guard writes to the same collection. Avoid structural changes during `foreach`.

[EventScore and InventoryScore](../../../samples/portable/src/Simulation.w3js) run on Lua 5.3 without Warcraft III.

## One-way binding

Import `using Bindings;`. The `INotifyPropertyChanged` interface declares `event Action<string> PropertyChanged;`. The implementing class provides a matching event and explicitly reports changes. Consumers can subscribe and unsubscribe through the interface. Only the declaring class can raise the event.

In the [sensor example](../../../samples/telemetry/src/Telemetry.w3js), the `Value` setter compares readings, stores the new value and calls `PropertyChanged(nameof(Value))`. The Lua host supplies `render`.

~~~csharp
public PropertyBinding BindGauge(IReading gauge, Action<float> render)
{
    return new PropertyBinding(gauge, nameof(gauge.Value), () => render(gauge.Value));
}
~~~

Construction invokes `render` immediately. A matching name or the empty string (refresh all) triggers another update. Call `Refresh()` to update manually. The binding ignores recursive refreshes while its callback runs. Call `Dispose()` to detach it when the target goes away. The [Lua test](../../../samples/telemetry/run.lua) runs without the game.

## Warcraft III

Import `Warcraft3`, `Frames` and `Timers`. Pass an existing button as `handle`. Calling `ListenForClicks` repeatedly creates just one native subscription. The existing `Click()` method still performs a click.

~~~csharp
var button = new ButtonFrame(handle, false);
button.Clicked += (sender, who) => { sender.SetText(GetPlayerName(who)); };
button.ListenForClicks();

var clock = new GameTimer();
clock.Tick += sender => sender.Pause();
clock.StartTicks(1.0);
~~~

Keep both wrappers alive and call `button.Dispose()` and `clock.Dispose()` when done. A borrowed button wrapper releases its own trigger and leaves the frame intact. The timer has a single schedule. Calling `StartTicks` replaces the current one. The native `event` handle type and existing `StartOnce`, `StartPeriodic` and `Subscribe` methods remain available.

### Frame controls

Call `ListenForChanges()` on the wrapper. Handlers receive the wrapper, the player and the new value. The final argument is a `float` for `SliderFrame.ValueChanged`, a `string` for `EditBoxFrame.TextChanged` and a `bool` for `CheckBoxFrame.CheckedChanged`. Checkboxes register two triggers. If the second registration fails, the first is rolled back.

### Units

Import `using Warcraft3;` and `using UnitEvents;`. Given an existing unit `owner` and an `Action<UnitEvents, unit, float>` handler named `onDamage`, opt in to incoming damage alone.

~~~csharp
var hero = new UnitEvents(owner);
hero.Damaged += onDamage;
bool listening = hero.ListenForDamage();
~~~

| Event | Enable with | Arguments after sender |
| --- | --- | --- |
| `Died` | `ListenForDeath()` | `unit killer` |
| `Damaged` | `ListenForDamage()` | `unit source`, `float damage` |
| `LevelChanged` | `ListenForLevelChanges()` | `int level` |
| `AbilityCast` | `ListenForCasts()` | `int abilityId`, `unit target` |
| `AbilityEffect` | `ListenForEffects()` | `int abilityId`, `unit target` |

The first argument is the `UnitEvents` wrapper. Use `sender.Handle()` to access the unit. `AbilityCast` maps to `EVENT_UNIT_SPELL_CAST` and `AbilityEffect` to `EVENT_UNIT_SPELL_EFFECT`. A spell without a unit target may pass `null` as `target`.

Repeated calls to the methods in the table and to `ListenForChanges()` reuse existing triggers. A registration failure returns `false` and allows a retry. Use `-=` to detach a handler. Calling `hero.Dispose()` releases the triggers and leaves the unit in the game.

CI runs the [Warcraft III example](../../../samples/FrameEventsDemo.w3js) with stub natives.
