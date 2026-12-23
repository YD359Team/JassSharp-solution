# Делегаты и callbacks

JASS# поддерживает типизированные callback-функции через встроенные типы \`Action\` и \`Func\`. Они компилируются в обычные Lua-функции; отдельный runtime-объект делегата не создаётся.

## Action

\`Action\` представляет callback без параметров и возвращаемого значения. \`Action<T1, ...>\` принимает от одного до шестнадцати параметров и возвращает \`void\`.

~~~csharp
Action<unit> onUnit = (unit target) =>
{
    Print(GetUnitName(target));
};

onUnit(myUnit);
~~~

Callback можно передавать обычной функции:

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

\`Func<TResult>\` описывает функцию без параметров с возвращаемым значением. \`Func<T1, ..., TResult>\` описывает функцию с одним или несколькими параметрами и возвращаемым значением. Последний параметр типа — тип результата.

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

Количество и типы параметров лямбды проверяются относительно ожидаемого типа callback. Возвращаемые значения внутри лямбды также проверяются. Глобальные функции и методы можно передавать как method group без явной лямбды:

## 0.3.0 в разработке

[События и наблюдаемые коллекции](wiki/ru/events.md)

В обоих режимах проекта сигнатура `Action`, `Func` или именованного делегата задаёт типы параметров лямбды. Для `Action` используйте вызов или блок, для `Func` — выражение или блок с возвратом значения.

~~~csharp
Func<int, int> twice = x => x * 2;
Func<int, int, int> sum = (a, b) => a + b;
Action<int> log = value => Print(value);
~~~

Можно опустить типы всех параметров или указать их у каждого. Одиночный параметр без типа можно записать без скобок. Для `var f = x => x + 1;` нет целевой сигнатуры. Укажите `Func<int, int>` вместо `var`.

## Ограничения текущей реализации

- В 0.2.0 укажите все типы параметров и тело в фигурных скобках.
- \`var\` не выводит тип самого делегата из лямбды автоматически: объявляйте \`Action<T>\` или \`Func<T, TResult>\` явно. Тип результата вызова уже типизированной переменной \`Func\` или именованного делегата выводится.
- \`Action\` и \`Func\` поддерживают до 16 параметров. \`Func<TResult>\` — форма \`Func\` без параметров; в остальных формах последний аргумент задаёт тип результата.
- Пользовательские `delegate` задают именованные сигнатуры callback и работают с лямбдами, глобальными функциями и method group. Пример: `delegate int DamageCalculator(unit target, int amount);`. Тип делегата стирается при генерации: runtime-объект не создаётся. При этом компилятор сохраняет сигнатуру для проверки вызовов и вывода типа результата.
- Method group поддерживает глобальные функции, static-методы, instance-методы и методы интерфейсов; instance-метод связывается с конкретным receiver через closure.
- Для Warcraft native-параметра \`code\` лямбда принимается как void callback, но native \`code\` не содержит метаданных сигнатуры, поэтому строгая проверка его параметров невозможна.

## Dictionary foreach

\`Dictionary<TKey, TValue>\` уже поддерживает \`foreach\`. Переменная \`var\` получает тип \`KeyValuePair<TKey, TValue>\`:

~~~csharp
Dictionary<int, string> names = new Dictionary<int, string>();
names.Add(1, "Footman");

foreach (var pair in names)
{
    Print(pair.Key, pair.Value);
}
~~~

Можно указать \`KeyValuePair<TKey, TValue>\` явно. \`Key\` и \`Value\` доступны только для чтения. Порядок обхода не гарантируется. Генератор Lua использует \`pairs()\` по внутренней таблице словаря.


## Контракты callback-функций Warcraft

Для native-функций, принимающих Warcraft `code`, компилятор проверяет известную семантическую сигнатуру callback:

- `Condition` и `Filter` принимают функцию без параметров с результатом `bool`.
- `TriggerAddAction`, `TimerStart`, `ForGroup`, `ForForce`, `EnumDestructablesInRect` и `EnumItemsInRect` принимают функцию без параметров с результатом `void`.

В качестве callback можно передать method group, lambda или переменную именованного делегата с совместимой сигнатурой. Обычная переменная типа Warcraft `code` сохраняет совместимость, поскольку её сигнатура неизвестна компилятору.
