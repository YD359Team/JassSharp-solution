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

CI exercises the [button and timer example](../../../samples/FrameEventsDemo.w3js) with stub natives.
