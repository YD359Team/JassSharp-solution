# Справочник языка

JASS# использует C#-подобный синтаксис, но не является полной реализацией C#. Семантика языка и генерируемого кода ориентирована на Warcraft III Lua runtime и автономный Lua backend.

## Namespace и импорты

Каждый исходник размещается внутри namespace:

~~~csharp
namespace MyMap
{
    using Warcraft3;

    void OnInit()
    {
    }
}
~~~

Директивы using подключают пространства имён исходников и модуль Warcraft3. Вызовы могут разрешаться по имени или через квалифицированное имя. Конфликты импортируемых типов и функций диагностируются до генерации.

## Типы и переменные

Базовые типы: int, float, bool, string, void, а также Warcraft handle-типы (unit, player, timer, effect, trigger и другие).

~~~csharp
int count = 10;
float speed = 270.0;
bool active = true;
string title = "JASS#";
var inferred = count;
~~~

var выводит тип из инициализатора. Это статический вывод типа, а не переход к динамическому типу.

Массивы объявляются как T[]; поддерживаются jagged arrays T[][]. Индексация в JASS# начинается с нуля, а Lua backend корректирует индексы для Lua-таблиц.

## Функции и методы

~~~csharp
int Add(int left, int right)
{
    return left + right;
}

int Multiply(int left, int right) => left * right;
~~~

Поддерживаются обычные функции, методы, статические методы, конструкторы и expression-bodied методы. Функции могут использовать перегруженные операторы.

## Оператор nameof

`nameof` возвращает имя проверенного символа как строковый литерал на этапе компиляции. Поддерживаются имена переменных, функций и типов, а также доступ к полям и методам через точку. Произвольные выражения и неизвестные члены отклоняются. Runtime reflection не используется.

~~~csharp
string typeName = nameof(Unit);
string methodName = nameof(Unit.TakeDamage);
string fieldName = nameof(unit.Life);
~~~

## Делегаты и callbacks

**Ветка 0.3.0.** В обоих режимах проекта сигнатура `Action`, `Func` или именованного делегата задаёт типы параметров лямбды. Для `Action` используйте вызов или блок, для `Func` — выражение или блок с возвратом значения.

~~~csharp
Func<int, int> twice = x => x * 2;
Func<int, int, int> sum = (a, b) => a + b;
Action<int> log = value => Print(value);
~~~

Можно опустить типы всех параметров или указать их у каждого. Одиночный параметр без типа можно записать без скобок. Для `var f = x => x + 1;` нет целевой сигнатуры. Укажите `Func<int, int>` вместо `var`.

[Автономный пример с датчиком](../../../samples/telemetry/src/Telemetry.w3js) работает в режиме `headless`. Обычный [Lua-скрипт](../../../samples/telemetry/run.lua) передаёт показания и принимает уведомления. Запустите из корня проекта с .NET 11 SDK и Lua 5.3. Warcraft III, MPQ и игровые API не требуются.

~~~sh
dotnet run --project src/JassSharp.Compiler -- map --project samples/telemetry
lua5.3 samples/telemetry/run.lua
~~~

При пороге 75 последовательность 70, 75, 80, 90, 75, 78 даёт два уведомления — 80 и 78. Для второго датчика скрипт передаёт обе функции из Lua.

В версии 0.2.0 используйте полную форму.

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

Callback можно вызывать как функцию и передавать другим функциям. Компилятор проверяет число и типы параметров лямбды, а также тип возвращаемого значения Func. Поддерживаются пользовательские объявления `delegate`, например `delegate void UnitAction(unit target);`. Такие типы задают сигнатуру callback на этапе компиляции и не создают отдельный runtime-объект. Лямбды и method group проверяются по объявленной сигнатуре.

Подробности и ограничения: [Делегаты и callbacks](../../callables.md).

## Классы и интерфейсы

Поддерживаются поля, методы, конструкторы, одиночное наследование классов и множественное наследование/реализация интерфейсов. Компилятор проверяет реализуемые контракты.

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

Параметризованные конструкторы базового класса пока не поддерживаются для автоматического вызова из конструктора наследника: базовый класс должен иметь конструктор без параметров.

Подробности: [Классы и интерфейсы](../../classes-and-interfaces.md).

## Свойства

С версии 0.3.0 свойства экземпляра доступны в обоих режимах. Автосвойство хранит значение в экземпляре. Если чтение требует вычислений, используйте выражение или блок `get`. Внутри `set` новое значение доступно через `value`.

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

Присваивание `hero.Health = 20` обновляет счётчик и вызывает событие только при изменении здоровья. При `hero.Health += 5` выполняются чтение и запись. Если объект возвращает функция, она вызывается один раз.

- `{ get; }` разрешает запись только в конструкторе объявившего класса для текущего экземпляра. Вычисляемое свойство без сеттера доступно только для чтения.
- `private set` разрешает запись внутри объявившего класса. В интерфейсе `get; set;` требует доступного сеттера того же типа. Обычное поле не реализует свойство интерфейса.
- По умолчанию автосвойства числовых типов равны нулю, `bool` — `false`, `string` — пустой строке. Массивы создаются отдельно для каждого экземпляра. Ссылки на объекты изначально равны `null`.
- Компилятор JASS# проверяет ограничения записи. Код на Lua имеет прямой доступ к хранилищу автосвойств. Пользовательские аксессоры вызываются и из Lua.
- Оба аксессора должны быть автоматическими или иметь реализацию. Поддерживаются `get => expression;` и `set => _field = value;`. Статические свойства и свойства без геттера пока недоступны.

В VS Code сниппет `propnotify` предполагает, что класс уже объявляет событие `PropertyChanged`. В [автономном примере](../../../samples/telemetry/src/Telemetry.w3js) это событие обновляет [привязку](events.md).

## Деструкторы

~~~csharp
public class TemporaryEffect
{
    ~TemporaryEffect()
    {
        // Explicit cleanup.
    }
}
~~~

Деструктор компилируется в метод Dispose(). Он не является финализатором CLR и не вызывается сборщиком мусора автоматически. Освобождение ресурсов выполняется явно.

## Условия и циклы

Поддерживаются if/else, while, do while, for, foreach, break, continue и return.

~~~csharp
for (int i = 0; i < 10; i++)
{
    if (i == 5)
        continue;

    Print(i);
}
~~~

foreach поддерживает массивы, Warcraft group, List<T>, ObservableCollection<T>, Queue<T>, Stack<T> и Dictionary<TKey, TValue>. Для Dictionary переменная var получает тип KeyValuePair<TKey, TValue>; пара предоставляет доступные только для чтения Key и Value. Обход словаря выполняется через pairs() в Lua, поэтому порядок элементов не гарантируется.

## Коллекции

Встроенные generic-коллекции:

- [ObservableCollection<T>](events.md) — `CollectionChanged`, `CollectionChange<T>`.
- List<T> — последовательность.
- Queue<T> — FIFO-очередь.
- Stack<T> — LIFO-стек.
- Dictionary<TKey, TValue> — словарь.
- KeyValuePair<TKey, TValue> — пара ключ/значение, используемая при обходе Dictionary.

Это встроенные реализации компилятора и стандартной библиотеки; пользовательские generic-классы пока не поддерживаются. См. [Коллекции](../../collections.md).

## Операторы и числа

Доступны арифметические, сравнительные, логические и побитовые операторы, перегрузка пользовательских операторов, hex-литералы и составные битовые присваивания.

JASS# использует 32-битную семантику int. Lua backend генерирует операторы Lua 5.3; JASS# XOR ^ преобразуется в Lua ~.

Подробности: [Операторы и математика](../../operators-and-math.md).

## Строки и интерполяция

Поддерживаются обычные строки, многострочные raw-строки и интерполяция. Для Unicode-строк библиотека Strings предоставляет операции с корректной обработкой UTF-8.

См. [Строки](../../strings.md).

## Rawcode и FourCC

Rawcode-литерал:

~~~csharp
int footmanId = 'hfoo';
~~~

Именованные константы стандартных объектов:

~~~csharp
int footmanId = Warcraft3.Units.Footman;
int paladinId = Warcraft3.Units.Paladin;
int bloodlustId = Warcraft3.Abilities.Bloodlust;
~~~

Строковый литерал в вызове FourCC сворачивается компилятором в целочисленный ID:

~~~csharp
int footmanId = FourCC("hfoo");
~~~

Для динамического аргумента вызов остаётся runtime-вызовом:

~~~csharp
string rawcode = GetConfiguredRawcode();
int objectId = FourCC(rawcode);
~~~

Компилятор сворачивает только литералы из четырёх ASCII-символов. Другие формы не переписываются. Стандартные каталоги содержат исходный ограниченный набор rawcode, а не полную базу Object Data карты.

Подробности: [Статические данные Warcraft III](../../warcraft-static-data.md).

## Function Hooks

Hooks позволяют оборачивать глобальные функции и Warcraft native-функции, вызывая original(...) для передачи управления следующему обработчику или оригинальной реализации. Порядок регистрации детерминирован; финализация происходит после регистрации всех модулей.

См. [Function Hooks](../../function-hooks.md).

## Lua interop

Для редких случаев предусмотрен Lua.Raw:

~~~csharp
Lua.Raw("""
    -- Lua code
    local value = 42
""");
~~~

Lua.Raw — отдельный statement, а не expression. Он не может использоваться как аргумент или присваиваться переменной. Старайтесь предпочитать типизированные API и стандартные библиотеки: сырой код обходит семантическую проверку JASS#.

Подробности: [Lua interop](../../lua-interop.md).

## Ограничения

JASS# не является полной копией C# или Lua. В частности, отсутствие в языке конструкции Lua не означает, что её можно безопасно вставить напрямую: возможности должны быть согласованы с типовой системой, codegen и Warcraft runtime. vJASS/JASS backend не поддерживается.
