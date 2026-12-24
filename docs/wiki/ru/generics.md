# Обобщённые классы

В предварительной версии 0.3.0 классы могут принимать один или несколько параметров типа. Компилятор проверяет аргументы конструктора, поля, свойства, события и методы экземпляра. В Lua все варианты одного класса используют общий код.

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

Внутри метода можно создать пару и подписаться на сигнал. Для этого подключите `using Events;` и `using Results;` в начале пространства имён.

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

Будет выведено `Room = 20`. У `pair.Key` тип `string`, у `pair.Value` тип `Result<int>`. Вызов `pair.Value.ValueOr(false)` приведёт к ошибке компиляции.

## Стандартная библиотека

| Импорт | Класс | Поведение |
| --- | --- | --- |
| `Events` | `Signal<T>` | `Emit(item)` синхронно вызывает обработчики события `Raised`. Методы `Subscribe` и `Unsubscribe` используют тот же список подписчиков, что и `+=` и `-=`. |
| `Bindings` | `ObservableValue<T>` | Задайте начальное значение в конструкторе. Запись в `Value` вызывает `Changed(previous, current)` только при изменении значения. Сравнение использует равенство Lua. |
| `Results` | `Result<T>` | Конструктор принимает значение и строку ошибки. При пустой строке или `null` свойство `IsSuccess` равно `true`. `ValueOr(fallback)` возвращает исходные `false` и `0` при успехе. |
| `Pooling` | `Pool<T>` | `Rent()` берёт последний свободный объект или вызывает фабрику. `Count` показывает число свободных объектов. `Clear()` освобождает ссылки на них. |

### Пул объектов

Класс `Reading` в [примере](../../../samples/generics/src/Generics.w3js) хранит число в свойстве `Number`.

~~~csharp
var pool = new Pool<Reading>(32, () => new Reading());
var sample = pool.Rent();
sample.Number = 0;
bool stored = pool.Return(sample);
~~~

Перед возвратом сбросьте состояние и снимите подписки. После возврата прекратите использовать объект. Лимит относится к свободным объектам. Метод `Return` возвращает `false` для `null`, дубликата в пуле или при заполнении пула. Пул не отслеживает происхождение объектов и не вызывает `Dispose()`. Ресурсы Warcraft III требуют явной очистки.

## Границы поддержки

Указывайте типы явно при создании. `Pair<int, int>` и `Pair<int, float>` несовместимы. Для создания экземпляра параметра типа передавайте `Func<T>` вместо `new T()`. Инициализируйте поля типа `T` явно, поскольку значение по умолчанию в Lua равно `nil`. Обобщённые методы, интерфейсы, базовые классы с аргументами типа, ограничения `where` и статические методы обобщённых классов пока не поддерживаются.

## Запуск без Warcraft III

Из корня репозитория с .NET 11 и Lua 5.3 выполните обе команды.

~~~sh
dotnet run --project src/JassSharp.Compiler -- map --project samples/generics
lua5.3 samples/generics/run.lua
~~~
