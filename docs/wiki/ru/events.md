# События и наблюдаемые коллекции

Версия 0.3.0. События экземпляров работают в обоих режимах сборки. Типом события служит `Action` или именованный делегат с результатом `void`.

~~~csharp
public delegate void HitHandler(int damage);

public class HitSource
{
    public event HitHandler Hit;
    public void Raise(int damage) { Hit(damage); }
}
~~~
Код, который использует источник, подписывается через `+=` и отписывается через `-=`. Только объявивший событие класс может его вызвать. Вызов без подписчиков безопасен. Чтение события как значения, присваивание через `=` и статические события не поддерживаются.

Обработчики запускаются синхронно в порядке подписки. Текущий вызов сохраняет свой список подписчиков. Изменения видны со следующего вызова, в том числе вложенного. Если один обработчик добавлен несколько раз, `-=` снимает последнее совпадение. Для метода используйте тот же экземпляр и имя метода. Для лямбды сохраните делегат в переменной.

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

Пример выведет `Add` и `Replace`. После отписки вызов `Clear` уже не попадёт в журнал. Поле `Kind` содержит строку. Уведомление приходит после изменения коллекции.

| Операция | Kind | Данные |
| --- | --- | --- |
| Add, Insert | Add | Index, NewItem |
| Присваивание по индексу | Replace | Index, OldItem, NewItem |
| Remove, RemoveAt | Remove | Index, OldItem |
| Move | Move | OldIndex, Index, OldItem, NewItem |
| Clear | Reset | Index и OldIndex равны -1 |

Индексы начинаются с нуля. Работают `Count`, `IndexOf`, `foreach` и `^1`. Удаление отсутствующего значения возвращает `false`. Оно и перемещение на тот же индекс не вызывают уведомления. Недопустимый индекс приводит к ошибке Lua до изменения коллекции. Обработчик может вызвать новое уведомление, поэтому избегайте безусловной записи в ту же коллекцию. Не изменяйте структуру коллекции во время обхода `foreach`.

[Примеры EventScore и InventoryScore](../../../samples/portable/src/Simulation.w3js) выполняются в Lua 5.3 без Warcraft III.

## Односторонняя привязка

Подключите `using Bindings;`. Интерфейс `INotifyPropertyChanged` объявляет `event Action<string> PropertyChanged;`. Реализующий класс объявляет событие с той же сигнатурой и сам сообщает об изменении. Через интерфейс можно подписаться и отписаться. Вызвать событие может только класс, в котором оно объявлено.

В [примере с датчиком](../../../samples/telemetry/src/Telemetry.w3js) сеттер свойства `Value` сравнивает показания, записывает новое значение и вызывает `PropertyChanged(nameof(Value))`. Аргумент `render` передаёт приложение на Lua.

~~~csharp
public PropertyBinding BindGauge(IReading gauge, Action<float> render)
{
    return new PropertyBinding(gauge, nameof(gauge.Value), () => render(gauge.Value));
}
~~~

Привязка сразу вызывает `render`, затем реагирует на совпадающее имя или пустую строку (обновить всё). Метод `Refresh()` обновляет значение вручную. Пока идёт обновление, эта же привязка игнорирует вложенные вызовы. Вызовите `Dispose()`, когда получатель больше не нужен. [Проверка на Lua](../../../samples/telemetry/run.lua) работает без игры.

## Warcraft III

Подключите `Warcraft3`, `Frames` и `Timers`. Параметр `handle` — существующая кнопка. Вызов `ListenForClicks` создаёт одну подписку на нативное событие. Повторный вызов безопасен. Метод `Click()` сохраняет своё прежнее назначение.

~~~csharp
var button = new ButtonFrame(handle, false);
button.Clicked += (sender, who) => { sender.SetText(GetPlayerName(who)); };
button.ListenForClicks();

var clock = new GameTimer();
clock.Tick += sender => sender.Pause();
clock.StartTicks(1.0);
~~~

Храните ссылки на обёртки, пока они нужны, затем вызовите `button.Dispose()` и `clock.Dispose()`. Обёртка с `ownsHandle = false` освобождает собственный триггер и оставляет исходную кнопку. У таймера один активный режим. Вызов `StartTicks` заменяет текущий график. Прежние `StartOnce`, `StartPeriodic`, `Subscribe` и нативный тип `event` доступны.

### Элементы интерфейса

Вызовите `ListenForChanges()` на обёртке. Обработчик получает обёртку, игрока и новое значение. У `SliderFrame.ValueChanged` это `float`, у `EditBoxFrame.TextChanged` — `string`, у `CheckBoxFrame.CheckedChanged` — `bool`. Чекбокс регистрирует два триггера. Если вторая регистрация не удалась, первая отменяется.

### Юниты

Подключите `using Warcraft3;` и `using UnitEvents;`. Если `owner` — существующий юнит, а `onDamage` имеет тип `Action<UnitEvents, unit, float>`, можно слушать только входящий урон.

~~~csharp
var hero = new UnitEvents(owner);
hero.Damaged += onDamage;
bool listening = hero.ListenForDamage();
~~~

| Событие | Включить | Аргументы после отправителя |
| --- | --- | --- |
| `Died` | `ListenForDeath()` | `unit killer` |
| `Damaged` | `ListenForDamage()` | `unit source`, `float damage` |
| `LevelChanged` | `ListenForLevelChanges()` | `int level` |
| `AbilityCast` | `ListenForCasts()` | `int abilityId`, `unit target` |
| `AbilityEffect` | `ListenForEffects()` | `int abilityId`, `unit target` |

Первый аргумент — `UnitEvents`. Метод `sender.Handle()` возвращает юнита. `AbilityCast` соответствует `EVENT_UNIT_SPELL_CAST`, а `AbilityEffect` — `EVENT_UNIT_SPELL_EFFECT`. Для способности без цели-юнита `target` может быть `null`.

Повторный вызов методов из таблицы и `ListenForChanges()` не создаёт дополнительных триггеров. При ошибке регистрации они возвращают `false`, и попытку можно повторить. Оператор `-=` снимает обработчик. Вызов `hero.Dispose()` освобождает триггеры и оставляет юнита в игре.

[Пример для Warcraft III](../../../samples/FrameEventsDemo.w3js) проверяется в CI на имитациях нативных функций.
