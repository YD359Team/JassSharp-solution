# Аудит Warcraft III API для JASS# 0.1.1

Дата аудита: 13 декабря 2026 года.

## Итог

В проверенных источниках последняя опубликованная версия Warcraft III Reforged — 3.0.1. Ветка 0.1.1 не должна добавлять неподтверждённые API только потому, что они встречаются в стороннем common.j или community-проекте.

Основные источники:

- [Официальные patch notes Forsaken Kingdom / 3.0.0 и 3.0.1](https://us.forums.blizzard.com/en/warcraft3/t/warcraft-iii-reforged-forsaken-kingdom-patch-notes/38400) — 3.0.0 от 12 сентября 2026 года, 3.0.1 от 7 октября 2026 года; раздел World Editor содержит перечень native-добавлений и переименований.
- [Warcraft III patch information](https://warcraft.wiki.gg/wiki/Warcraft_III_patch_information)
- [JassDoc Reforged](https://www.wc3jass.com/login/jassdoc.php) — версия common.j в базе на дату последней ревизии, указанную сайтом.
- [W3CE common.j](https://github.com/Warcraft-III-Community-Edition/W3CE/blob/main/Scripts/common.j) — полезен для сверки, но включает расширения Warcraft III Community Edition.

## Проверенное покрытие 3.0.0 и 3.0.1

Все проверенные функции 3.0.0/3.0.1 присутствуют в NativeSigs, NativeCatalog и VS Code completion. В отдельный unit test добавлена проверка сигнатур и регистрации 40 функций из этих изменений.

Проверены следующие группы:

- Сброс cooldown атаки, управление cooldown способностей и включение/выключение аур.
- Управление анимацией спецэффектов.
- Сброс талантов, фильтрация случайных предметов и лечение через BlzUnitHeal.
- Удаление эффекта через BlzRemoveEffect.
- Настройки hotkey target lock камеры и абсолютной громкости тематической музыки.
- Blz-prefixed варианты API экипировки и сумок: получение экипированных предметов, проверка слотов, экипировка/снятие предметов, тип экипировки, тег предмета и цвет предмета.

Особенно важные сигнатуры:

| Native | Результат и параметры |
|---|---|
| BlzUnitHeal | float(unit, unit, float, bool, bool) |
| BlzRemoveEffect | void(effect) |
| ChooseRandomItemExWithFilterAndIncludes | int(itemtype, int, equipmentType, itemTag, bool, bool) |
| BlzResetUnitTalents | void(unit) |
| BlzGetCameraAllowsHotkeyTargetLock | bool() |
| SetThematicMusicAbsoluteVolume | void(int) |

В документации 3.0.1 сохранено предупреждение: для нового кода следует предпочитать Blz-prefixed имена функций экипировки. Старые варианты оставлены в каталоге ради совместимости, но patch notes указывают на их возможное удаление в будущем.

## Что намеренно не добавлено

Сверка сторонних каталогов показывает функции, которые нельзя автоматически считать частью поддерживаемого retail API:

- BlzFourCC2S и BlzS2FourCC — закомментированные объявления, не следует регистрировать их как рабочие natives.
- BlzDeleteHeroAbility — историческое/удалённое объявление, не подтверждённое как доступный native целевого runtime.
- BlzGetDestructableSkin и BlzSetDestructableSkin — скрытые/непереносимые API; не добавлять без проверки в целевом клиенте.
- Ce-prefixed функции — расширения Warcraft III Community Edition, не стандартный retail API.
- RequestExtra* и другие функции из сторонних наборов — не включать без подтверждения официального runtime.

W3CE common.j содержит дополнительные типы и natives, отсутствующие в обычном клиенте. Поэтому он полезен как источник для исследования, но не является достаточным основанием для регистрации API в JASS#.

## FourCC

В Lua runtime Warcraft III доступен helper FourCC. При этом строковые conversion natives BlzFourCC2S и BlzS2FourCC нельзя считать надёжным заменителем.

JASS# теперь распознаёт FourCC(string) и сворачивает вызов в compile-time, если аргумент — строковый литерал из четырёх ASCII-символов:

~~~csharp
int footmanId = FourCC("hfoo");
~~~

Lua получает числовой rawcode ID, а не runtime-вызов FourCC. Для динамической строки вызов остаётся runtime-вызовом:

~~~csharp
int objectId = FourCC(configuredRawcode);
~~~

Также доступны rawcode-литералы вида 'hfoo' и именованные константы стандартной библиотеки Warcraft3.Units / Warcraft3.Abilities. Старые специальные выражения J.Units / J.Skills удалены.

## Где поддерживать API

При добавлении или изменении retail native необходимо обновить:

1. src/JassSharp.Compiler/NativeSigs.cs
2. src/JassSharp.Compiler/Runtime/NativeCatalog.cs
3. src/jasssharp-vscode/src/completion.ts
4. tests/fixtures и/или tests/JassSharp.Compiler.Tests
5. документацию с источником и версией игры

Наличие функции только в одном каталоге считается неполной интеграцией. Не добавляйте скрытые natives или функции сторонних модификаций без отдельного подтверждения.
