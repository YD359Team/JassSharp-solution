# Warcraft API и стандартные библиотеки

## Версии Warcraft III

Актуальная документированная линия API проекта — Warcraft III Reforged 3.0.x.

- [3.0.0 API](../../warcraft-3-0-0.md) — сброс атаки, управление кулдаунами способностей, ауры и анимации спецэффектов.
- [3.0.1 API](../../warcraft-3-0-1.md) — сброс талантов, фильтрация случайных предметов, лечение, удаление эффектов, настройки камеры и новые Blz-prefixed варианты API экипировки.

В 3.0.1 появились Blz-prefixed варианты ряда функций экипировки. Для нового кода следует предпочитать Blz-имена; старые варианты сохранены в каталоге для совместимости, но их дальнейшее существование в runtime не гарантируется.

Не следует автоматически регистрировать скрытые или сторонние natives. W3CE, UJAPI и другие проекты могут добавлять собственные расширения. Наличие объявления в стороннем common.j не доказывает наличие функции в обычном клиенте Warcraft III.

## Подключение API

В режиме wc3 символы Warcraft API доступны в стандартном контексте проекта. В headless подключение выполняется явно:

~~~csharp
using Warcraft3;
~~~

Компилятор знает типы, сигнатуры native-функций, константы и расширенные члены. Это статическая база знаний; она не эмулирует Warcraft III runtime в автономной Lua-программе.

## Стандартные библиотеки

Исходники библиотек находятся в standard-library/. Они встраиваются в компилятор и доступны как часть проекта.

| Модуль | Назначение |
|---|---|
| [BitFlags](../../../standard-library/BitFlags.w3js) | Проверка и изменение отдельных флагов в маске типа int |
| [TileGrid](../../../standard-library/TileGrid.w3js) | Координаты клеток и прямоугольные области на сетке |
| Math | Математические функции, интерполяция, ограничение диапазона и углы |
| Vectors | Vector2, Vector3, векторные операции |
| Geometry | Circle, Rect2, LineSegment2 |
| Strings | UTF-8-ориентированные строковые операции |
| Timers | Обёртка над Warcraft timer с управлением жизненным циклом |
| Groups | Обёртка над Warcraft unit group и перечислением |
| Abilities | Уровни, кулдауны и generic ability fields |
| Frames | Базовые Frame wrappers и типизированные элементы интерфейса |
| Colors | RGBA, преобразования, текстовая разметка и применение к Warcraft-объектам |
| FloatingText | Управление плавающими текстовыми тегами |
| Lightning | Создание, перемещение и оформление молний |
| Effects | Удаление спецэффектов |
| Inventory | Экипировка, сумки, таланты и RPG-компоненты |
| RpgStats | Боевые и RPG-характеристики |
| Camera | Настройки камеры и hotkey target lock |
| Audio | Настройки тематической музыки |

Подробные страницы: [Frames](../../frames.md), [Timers](../../timers.md), [Groups](../../groups.md), [Abilities](../../abilities.md), [Inventory/RPG](../../inventory-rpg.md), [RPG Stats](../../rpg-stats.md), [Colors](../../colors.md), [Effects](../../effects.md), [Floating Text](../../floating-text.md), [Lightning](../../lightning.md), [Camera/Audio](../../camera-audio.md).

### TileGrid

Подключите `using TileGrid;`. Метод `tile.Offset(dx, dy)` возвращает новую клетку. `ManhattanDistance` считает шаги по горизонтали и вертикали, а `IsAdjacent` проверяет соседство по стороне. Диагональные клетки соседями не считаются.

Область `new TileBounds(0, 0, 10, 10)` включает клетки с координатами от 0 до 9 по каждой оси. `Contains` проверяет принадлежность клетки, `IsEmpty` выявляет пустые области. `Intersects` возвращает `false`, если области только касаются границами.

### BitFlags

После `using BitFlags;` метод `flags.HasAllFlags(mask)` проверяет наличие всех битов маски, а `flags.HasAnyFlag(mask)` — хотя бы одного. Для нулевой маски они возвращают `true` и `false` соответственно. Методы `WithFlags`, `WithoutFlags` и `ToggleFlags` возвращают новое число. Чтобы сохранить результат, присвойте его обратно переменной.

~~~csharp
flags = flags.WithoutFlags(Cast).WithFlags(Move);
~~~

## Object-data fields

Для generic field natives используются типизированные handle-типы полей: ability, unit, item и их варианты. Справочник констант: [Object-data field constants](../../object-data-fields.md).

## Игровые характеристики Reforged

Ability Amp, Ability Vamp, Ability Speed, Mana Efficiency, критические характеристики и Resolve не следует представлять вымышленными native-функциями. Поддержка должна опираться на подтверждённые поля, natives или документированный интерфейс игровых данных.

См. [Reforged gameplay stats](../../reforged-gameplay-stats.md).

## Добавление нового native

Новое объявление должно быть согласовано в нескольких слоях:

1. NativeSigs.cs — сигнатура, тип результата и типы параметров для semantic checker.
2. Runtime/NativeCatalog.cs — каталог символов Warcraft API, если функция действительно относится к целевому runtime.
3. src/jasssharp-vscode/src/completion.ts — completion и сигнатура для редактора.
4. Smoke/unit tests — проверка распознавания, типов и генерируемого Lua.
5. Документация — версия игры, источник, ограничения и примеры.

Не угадывайте сигнатуру по имени функции. Проверяйте её по актуальному common.j и официальным patch notes. Для спорных или скрытых функций требуется подтверждение работоспособности в целевом игровом клиенте.


Полный результат сверки: [Аудит Warcraft API 0.1.1](../../warcraft-api-audit-0.1.1.md).
