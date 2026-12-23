# Инструменты и тестирование

## CLI

Основные команды:

~~~powershell
dotnet run --project src/JassSharp.Compiler -- check path/to/File.w3js
dotnet run --project src/JassSharp.Compiler -- build path/to/File.w3js --target lua
dotnet run --project src/JassSharp.Compiler -- map --project path/to/Project
dotnet run --project src/JassSharp.Compiler -- objects samples/objects
dotnet run --project src/JassSharp.Compiler -- catalog samples/objects/bin/objects/war3map.w3u
dotnet run --project src/JassSharp.Compiler -- objects pack samples/objects/bin/objects objects.w3o
dotnet run --project src/JassSharp.Compiler -- objects split objects.w3o extracted
~~~

- check — синтаксическая и семантическая проверка.
- build — генерация Lua для отдельного исходника.
- map — сборка проекта Warcraft III или автономного проекта по jasssharp.json.

Для проекта Warcraft III можно использовать --run, если в конфигурации задан путь к игре. Headless-проекты не поддерживают запуск через map --run.

## Конфигурация проекта

Основные свойства jasssharp.json:

| Свойство | Назначение |
|---|---|
| mode | wc3 или headless; по умолчанию wc3 |
| target | Цель генерации; сейчас lua |
| entry | Основной исходный файл; если не указан, обрабатывается каталог src |
| output | Путь к Lua-файлу для headless-проекта |
| map | Каталог распакованной карты или файл .w3x |
| newObjectFiles | Заведомо отсутствующие в архиве таблицы, которые разрешено создать при ошибке извлечения |
| mpqTool | MPQ packer для упаковки карты |
| game | Путь к Warcraft III для --run |
| strictUnknownCalls | Делает неизвестные вызовы ошибками |

Пути могут быть относительными к каталогу проекта. Не добавляйте game в headless-проект.

## Visual Studio Code

Исходный код расширения находится в src/jasssharp-vscode.

~~~powershell
cd src/jasssharp-vscode
npm.cmd ci
npm.cmd test
npm.cmd run package
~~~

Настройки:

- jasssharp.compilerPath — путь к jasssharp.exe или jasssharp.dll; пустое значение означает поиск в PATH.
- jasssharp.projectFile — имя или путь к jasssharp.json.
- jasssharp.gamePath — путь к Warcraft III.
- jasssharp.editorPath — путь к World Editor.
- jasssharp.mpqToolPath — путь к MPQ-инструменту.

Расширение поддерживает подсветку, IntelliSense, hover, диагностику сохранённых файлов, semantic highlighting, Allman formatting, команды сборки Lua/карты и запуска карты.

### Обозреватель символов

1. Откройте .w3js и раскройте **JASS# Symbols** в проводнике VS Code. Можно вызвать **JASS#: Show Symbols** из палитры команд.
2. В пространстве имён выберите класс, метод или поле. Щелчок по имени открывает исходник и выделяет объявление. Внутри методов видны параметры и локальные переменные, включая счётчики циклов.
3. Раскройте **Base types** или **Derived types** для перехода к родительским типам, наследникам и реализациям интерфейсов. Для обхода нескольких уровней установите курсор на объявление типа и вызовите **Show Type Hierarchy**.
4. Для текущего файла используйте **Outline**, хлебные крошки или Ctrl+Shift+O. Они работают и для несохранённых изменений.

Обозреватель читает .w3js внутри активного каталога src. Вне src он использует открытую папку рабочей области без вложенных проектов src. Для отдельного файла без рабочей области доступна структура этого файла. Кнопка обновления сбрасывает индекс.

Индекс строится по исходному тексту без запуска CLI. Неоднозначные связи и типы без исходников пропускаются. Для `var x = new T()` показывается T, в остальных случаях возможна метка var. Дерево показывает объявления, значения переменных во время выполнения здесь недоступны.

### Навигация и переименование

| Действие | Команда |
|---|---|
| Перейти к объявлению | F12 |
| Найти ссылки | Shift+F12 |
| Просмотреть входящие и исходящие вызовы | Show Call Hierarchy |
| Переименовать локальную переменную или параметр | F2 |

Щелчок по числу ссылок над функцией или методом открывает список мест использования. Отключить счётчики можно через `"jasssharp.referencesCodeLens": false`. Для методов учитывается статический тип получателя и его базовые типы. Граф отображает прямые вызовы. Косвенные вызовы через делегаты, сложные цепочки выражений, интерполяцию и встроенный Lua индекс может пропустить.

F2 доступна в теле одной функции или метода. Расширение проверяет имя, области видимости блоков и циклов. При затенении, конфликте имён, лямбде с блочным телом, интерполяции или встроенном Lua операция отклоняется. Поля, методы и типы пока переименовывайте вручную с проверкой ссылок.

## Тесты компилятора

Unit-тесты:

~~~powershell
dotnet test tests/JassSharp.Compiler.Tests/JassSharp.Compiler.Tests.csproj -c Release
~~~

Smoke-тесты:

~~~powershell
./tests/run-smoke.ps1
~~~

Smoke-набор проверяет компиляцию корректных и некорректных программ, диагностику типов, namespaces, интерфейсы, хуки, коллекции, Warcraft API, стандартные библиотеки и Lua-кодогенерацию.

Lua runtime integration tests запускаются на Linux с Lua 5.3:

~~~bash
bash ./tests/run-lua-runtime-smoke.sh
~~~

Этот набор выполняет сгенерированный Lua и проверяет поведение hook chains и строковых функций, а не только наличие ожидаемых фрагментов в output.

## CI и релизы

Workflow .github/workflows/release.yml выполняется для push, pull request и Git tags. Он запускает unit/smoke tests компилятора, Lua runtime integration tests, тесты VS Code extension, упаковку VSIX и публикацию компилятора.

Релиз создаётся Git-тегом v<Version>. Версия должна совпадать с Version.props; текст релиза извлекается из одноимённого раздела CHANGELOG.md. После проверки CI прикладывает архив компилятора и VSIX к GitHub Release.

## Отладка проблем

1. Сначала выполните check, чтобы отделить синтаксические и семантические ошибки от ошибок упаковки карты.
2. Затем соберите отдельный Lua-файл через build и изучите результат в bin.
3. Для проблем runtime проверьте фактический Lua в Warcraft III или запустите подходящий тест под Lua 5.3.
4. Для неизвестных native-функций проверьте сигнатуру в common.j целевой версии игры. Не добавляйте скрытые API без проверки в клиенте.
5. При изменении компилятора добавьте регрессионный тест до обновления документации.
