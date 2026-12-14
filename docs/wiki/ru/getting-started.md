# Начало работы

## Требования

- .NET SDK 11.0.
- Warcraft III Reforged и World Editor — только для сборки и запуска карт.
- MPQ-инструмент — только для упаковки карты.
- Visual Studio Code — если требуется редакторская интеграция.

## Получение компилятора

~~~powershell
git clone https://github.com/YD359Team/JassSharp-solution.git
cd JassSharp-solution
dotnet build "JassSharp solution.slnx" -c Release
~~~

CLI доступен через проект компилятора:

~~~powershell
dotnet run --project src/JassSharp.Compiler -- --help
~~~

## Проект Warcraft III

Рекомендуемая структура:

~~~text
MyMap/
├── jasssharp.json
├── src/
│   └── Main.w3js
├── map/
│   └── war3map.w3i
├── tools/
│   └── mpqtool.exe
├── obj/
└── bin/
~~~

Минимальный jasssharp.json:

~~~json
{
  "mode": "wc3",
  "map": "map",
  "target": "lua",
  "entry": "src/Main.w3js",
  "mpqTool": "tools/mpqtool.exe",
  "game": ""
}
~~~

Минимальный исходник:

~~~csharp
namespace MyMap
{
    using Warcraft3;

    void OnInit()
    {
        player localPlayer = Player(0);
        unit hero = CreateUnit(
            localPlayer,
            FourCC("Hpal"),
            0.0,
            0.0,
            270.0
        );
    }
}
~~~

Сборка карты:

~~~powershell
dotnet run --project src/JassSharp.Compiler -- map --project .
~~~

Результат по умолчанию сохраняется в bin/JassSharpMap.w3x. Для запуска после сборки укажите путь к игре в game или через переменную окружения JASSSHARP_GAME, затем используйте --run.

Свойство map указывает либо на каталог с распакованным содержимым карты, либо на существующий файл .w3x. Для упаковки нужен MPQ packer; для изменения готового архива может потребоваться mpqcli или MPQEditor.

## Автономный Lua-проект

Режим headless не требует Warcraft III, карты, World Editor и MPQ-инструментов.

~~~text
MyLuaProject/
├── jasssharp.json
├── src/
│   └── Main.w3js
└── bin/
~~~

Конфигурация:

~~~json
{
  "mode": "headless",
  "target": "lua",
  "entry": "src/Main.w3js",
  "output": "bin/Main.lua"
}
~~~

Исходник:

~~~csharp
namespace MyLuaProject
{
    public int Add(int left, int right) => left + right;

    public void Run()
    {
        Print(Add(2, 3));
    }
}
~~~

Сборка:

~~~powershell
dotnet run --project src/JassSharp.Compiler -- map --project .
~~~

В headless-режиме не создаются Warcraft entry points main() и config(). Функции остаются в Lua-модуле, но автоматически не вызываются. Print(...) транслируется в Lua print(...).

Для использования типов и символов Warcraft API в headless-проекте требуется using Warcraft3;. Это включает проверку символов, но не поставляет Warcraft runtime в автономный Lua-файл.

## Проверка и сборка отдельных файлов

~~~powershell
dotnet run --project src/JassSharp.Compiler -- check samples/fireball.w3js
dotnet run --project src/JassSharp.Compiler -- build samples/fireball.w3js --target lua
~~~

Команда check выполняет семантическую проверку. build генерирует Lua рядом с исходником, в каталоге bin.

## Строгая проверка неизвестных вызовов

По умолчанию неизвестные функции остаются предупреждениями — это позволяет вызывать внешние Lua-функции. Чтобы сделать неизвестные вызовы ошибками, добавьте в jasssharp.json:

~~~json
{
  "strictUnknownCalls": true
}
~~~

Опция действует в wc3 и headless и проверяет неизвестные функции и методы объектов с определяемым типом.
