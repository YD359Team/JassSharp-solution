# JASS#

[Русский](README.md) | **English**

[Documentation wiki](docs/wiki/README.md) · [GitHub Wiki](https://github.com/YD359Team/JassSharp-solution/wiki)

[Publishing the VS Code extension](docs/publishing-vscode-marketplace.en.md)

[Warcraft III static data](docs/warcraft-static-data.en.md)

JASS# is a C#-style language for Warcraft III Reforged scripting and standalone compilation of <code>.w3js</code> source files to Lua.

The repository contains a .NET 11 compiler/CLI and a Visual Studio Code extension with syntax highlighting, IntelliSense, diagnostics, formatting, and build commands.

[Map objects and portable gameplay](docs/object-data.en.md)

## Examples for 0.3.0

### Turn order and action history

Inside a function, write a collection as `[1, 2]` or `{ 1, 2 }`. The compiler takes the type from context. Empty brackets create an empty collection, for example `List<int> ids = [];`. With `var`, supply the type on the right, as in `var ids = new List<int> { 1, 2 };`.

~~~csharp
int[] rolls = [1, 2];
List<int[]> waves = [rolls, [7, 8]];
rolls = [9, 10];
Queue<int> turns = [waves[0][0], waves[0][1]];
Stack<int> undo = [7, rolls[0]];
ObservableCollection<int> history = [turns.Dequeue(), undo.Pop()];
Dictionary<string, int> stats = [ ["speed"] = 2, ["speed"] = 5 ];
~~~

Reassigning `rolls` leaves the original array in `waves[0]`. The queue yields `1`, the stack yields `9` and `stats["speed"]` ends up as `5`. For duplicate detection use a pair such as `{ "speed", 2 }` inside the dictionary.

Run the [collection checks](samples/collections/run.lua) from the repository root with .NET 11 SDK and Lua 5.3. They also check evaluation order and duplicate keys.

~~~sh
dotnet run --project src/JassSharp.Compiler -- map --project samples/collections
lua5.3 samples/collections/run.lua
~~~

### Cooldowns in a standalone simulation

Place `//`, `///` or `/** … */` directly above a declaration without a blank line. VS Code displays the description on hover and in completion details. Signature help highlights the active parameter and shows its `<param>` text.

~~~csharp
namespace Rules
{
    public constexpr int TicksPerSecond = 32;

    /// <summary>Convert seconds to simulation ticks.</summary>
    /// <param name="seconds">Duration in whole seconds.</param>
    /// <returns>Number of ticks.</returns>
    public constexpr int Ticks(int seconds) => seconds * TicksPerSecond;

    public constexpr int Cooldown = Ticks(3);
    public int ReadyAt(int now) => now + Cooldown;
    public int BuffTicks(int seconds) => Ticks(seconds);
}
~~~

In the [Rules sample](samples/constexpr/src/Rules.w3js) the compiler computes `Cooldown` at build time. Calling `ReadyAt(10)` returns `106`. A dynamic duration in `BuffTicks(seconds)` still calls the Lua function.

### A Warcraft III button

Pass an existing button frame to `Menu.Bind`. A click changes its caption to the player’s name. See [FrameEventsDemo](samples/FrameEventsDemo.w3js) for more event handlers.

~~~csharp
namespace Hud
{
    using Warcraft3;
    using Frames;

    public class Menu
    {
        public static ButtonFrame Bind(framehandle handle)
        {
            var button = new ButtonFrame(handle, false);
            button.Clicked += (sender, who) => { sender.SetText(GetPlayerName(who)); };
            button.ListenForClicks();
            return button;
        }
    }
}
~~~

## Language and library features

[Collection initializers and target-typed `new()`](samples/collections/src/Loadout.w3js) work in `wc3` and `headless`. The compiler infers the type of each item from `List<Gear>`.

~~~csharp
List<Gear> items = new() { new("Bow") { Power = 8 }, new("Knife") { Power = 3 } };
Dictionary<string, int> bonuses = { ["speed"] = 5, ["range"] = 1 };
~~~

[Object initializers](samples/initializers/src/Heroes.w3js) assign properties after construction. In `new Hero(7) { Name = "Scout", MaxHealth = 120, Health = 150 }`, the `Health` setter sees the new limit and stores `120`.

In VS Code, type `using ` or `using Warcraft3.` to choose a module. IntelliSense also suggests writable fields and properties in project class initializers. Press **Ctrl+Space** to open the list manually.

[Readonly structs](docs/wiki/en/language-reference.md#readonly-struct) support compact declarations such as `readonly struct Point(int X, int Y);`. Two points with the same coordinates compare equal. In the [TileGrid example](samples/structs/src/Tiles.w3js), the compiler calculates squared distance without creating a Lua table for the temporary point.

[Extension methods](docs/wiki/en/language-reference.md#extension-methods) support calls such as `degrees.Clamp(0.0, 360.0).DegToRad()`. The [BitFlags](standard-library/BitFlags.w3js) module adds bit mask operations. The [standalone example](samples/extensions/src/Effects.w3js) removes casting permission while preserving other flags.

[constexpr](docs/wiki/en/language-reference.md#constexpr) evaluates values at build time. In the [standalone example](samples/constexpr/src/Rules.w3js), the compiler replaces `Ticks(3)` with `96` while `Ticks(seconds)` with a dynamic argument calls the same function in Lua. Both modes support `if`, `else`, early returns and compile-time calls to `Math.Clamp`, `Math.InverseLerp`, `Math.DegToRad` and `Math.Lerp`.

[Method and constructor overloads](samples/overloads/src/Overloads.w3js) work in both modes. The compiler selects a signature from the argument types and emits a direct Lua call. The `this(10)` → `base(initial)` chain initializes a single instance. Scripts include only the collection helpers they use.

Run the example without Warcraft III from the repository root

~~~sh
dotnet run --project src/JassSharp.Compiler -- map --project samples/overloads
lua5.3 samples/overloads/run.lua
~~~

With `[Inline]`, the compiler can translate `Square(dx) + Square(dy)` into `((dx * dx) + (dy * dy))`. The [inlining rules](docs/wiki/en/language-reference.md#arithmetic-inlining) preserve single evaluation of arguments.

[Generic classes](docs/wiki/en/generics.md) let you store and exchange typed data. Use `Signal<T>`, `Pool<T>`, `Result<T>` and `ObservableValue<T>` in either mode. The [standalone sample](samples/generics/src/Generics.w3js) sends readings through a `Signal<Pair<string, Result<int>>>`.

[Properties](docs/wiki/en/language-reference.md#properties) work in `headless` and `wc3`. In the [sensor example](samples/telemetry/src/Telemetry.w3js), assigning `gauge.Value = 25` calls the setter and notifies observers when the reading changes. VS Code offers `prop` for auto-properties and `propnotify` for properties with change notifications.

[Events and observable collections](docs/wiki/en/events.md) · `event`, `+=`, `-=`, `ObservableCollection<T>`

Interfaces can declare events in both modes. The `Bindings` module connects a model to a refresh callback through `INotifyPropertyChanged` and `PropertyBinding`. The [Warcraft III example](samples/FrameEventsDemo.w3js) covers damage, death, level changes, spells, frame events and timer ticks.

~~~csharp
var items = new ObservableCollection<int>();
Action<CollectionChange<int>> log = change => Print(change.Kind);
items.CollectionChanged += log;
items.Add(10);
items[^1] = 20;
items.CollectionChanged -= log;
items.Clear();
~~~

[Language and portable library roadmap](ROADMAP.md)

In either project mode, an `Action`, `Func` or named delegate supplies the lambda parameter types. Use a call or a block for an action. For a function, use an expression or a block that returns a value.

~~~csharp
Func<int, int> twice = x => x * 2;
Func<int, int, int> sum = (a, b) => a + b;
Action<int> log = value => Print(value);
~~~

The [sensor example](samples/telemetry/src/Telemetry.w3js) runs in `headless` mode. A [standalone Lua script](samples/telemetry/run.lua) supplies readings and receives alerts. Run from the repository root with the .NET 11 SDK and Lua 5.3. No Warcraft III installation, MPQ tools or game APIs are required.

~~~sh
dotnet run --project src/JassSharp.Compiler -- map --project samples/telemetry
lua5.3 samples/telemetry/run.lua
~~~

At a threshold of 75, the readings 70, 75, 80, 90, 75, 78 trigger alerts at 80 and 78. The second sensor uses Lua functions for both callbacks.

## Quick start for 0.3.0

Run these commands from the repository root with the .NET 11 SDK. No game installation is required.

```powershell
dotnet run --project src/JassSharp.Compiler -- map --project samples/portable
dotnet run --project src/JassSharp.Compiler -- objects samples/objects
dotnet run --project src/JassSharp.Compiler -- catalog samples/objects/bin/objects/war3map.w3u
```

[The standalone example](samples/portable/src/Simulation.w3js) compiles to `samples/portable/bin/Simulation.lua`. It covers cooldowns and periodic damage (Timing), loot selection (Randomness) and projectile interception (Targeting).

[Map declarations](samples/objects/src/MapUnits.w3js) generate unit, item and ability tables under `samples/objects/bin/objects`. The `catalog` command prints named rawcode constants. VS Code shows IDs and object kinds after saving.

The portable example also covers stat modifiers (Stats), weighted rewards (Loot) and animation curves (Easing). Use `objects pack` and `objects split` to exchange .w3o files with the Object Editor. Add `--wts war3map.wts` to `catalog` to resolve localized names.

Use `StateMachine` and `Events` for [attack phases and events](docs/object-data.en.md#attack-phases-and-events).

Use `GoldCost(140)`, `ManaCost(65, 2)` and `Cooldown(4.5, 2)` in object declarations. Configure [objectMetadata](docs/object-data.en.md#slk-field-validation) to validate fields against SLK tables from your game version. In VS Code press Ctrl+Space after the two rawcodes to insert an SLK field.

Use `Scheduler`, `StatusEffects`, `SpatialGrid` and `Pathfinding` for delayed actions, stacking effects, nearby targets and A* routes. [Examples and behavior](docs/object-data.en.md#time-effects-and-pathfinding).

## Requirements

Building the compiler requires the .NET 11 SDK. The repository pins the current servicing SDK in the root <code>global.json</code> and allows newer .NET 11 feature bands and patch releases.

## Version and changelog

The root [Version.props](Version.props) file is the single source of version information. MSBuild reads the compiler version from it; the extension synchronization script updates <code>package.json</code> and <code>package-lock.json</code> before compilation and VSIX packaging. A GitHub Release must use the <code>v&lt;Version&gt;</code> tag matching this file.

All changes are tracked in [CHANGELOG.md](CHANGELOG.md).

To release from `master`, push a commit whose entire message is `Release JASS# v<Version>` using the version from `Version.props`. After validation, CI tags the tested commit and publishes its assets. A tag pointing to a different commit blocks publication.

Pushing a <code>v&lt;Version&gt;</code> Git tag starts CI. CI verifies the tag against <code>Version.props</code>, runs compiler and Lua runtime tests, extracts the matching section from <code>CHANGELOG.md</code>, and creates a GitHub Release. A missing or empty changelog section blocks publication. The release includes a Windows x64 compiler archive (framework-dependent; requires the .NET 11 Runtime) and a VS Code <code>.vsix</code> package. Stable tags also publish the extension to the Visual Studio Code Marketplace through GitHub Actions OIDC Trusted Publishing.

## Features

- Classes, fields, methods, constructors, static methods, and expression-bodied methods (<code>int Add(int a, int b) =&gt; a + b;</code>); single class inheritance; multiple interface inheritance/implementation with contract validation.
- Warcraft III type compatibility, including the <code>handle → agent → widget → unit/item/destructable</code> hierarchy and the <code>HandleId</code> property on handle subtypes.
- <code>break</code>, <code>continue</code>, and <code>return;</code> control flow in loops and void methods.
- Primitive types <code>int</code>, <code>float</code>, <code>bool</code>, and <code>string</code>, plus Warcraft III handle types.
- Local variable type inference with <code>var</code>.
- Type compatibility checks and diagnostics for invalid assignments and calls.
- Overloaded arithmetic, comparison, and user-defined operators.
- Function Hooks for global and Warcraft III native functions, with typed <code>original(...)</code> calls and deterministic hook ordering.
- Arrays and jagged arrays (<code>T[][]</code>) with zero-based indexing in source code.
- Compile-time folding of literal <code>FourCC("hfoo")</code> calls into integer rawcode IDs; dynamic values remain runtime calls.
- Built-in unit and ability rawcode catalogs in the `Warcraft3.Units` and `Warcraft3.Abilities` modules; constants are folded at compile time.
- <code>while</code>, <code>do while</code>, <code>for</code>, and <code>foreach</code> loops (Lua backend), including <code>Dictionary&lt;TKey, TValue&gt;</code> iteration with inferred <code>KeyValuePair&lt;TKey, TValue&gt;</code> values.
- Typed callbacks through <code>Action</code> and <code>Func</code>, with lambda parameter and return-type validation.
- Namespaces, <code>using</code> directives, and cross-file dependency resolution.
- `check` and `build` check symbols in the source and its imports. The `map` command validates all included modules. Qualify ambiguous references with the namespace name.
- Built-in Warcraft III API support and standard libraries for <code>Math</code>, <code>TileGrid</code>, <code>BitFlags</code>, <code>Strings</code>, <code>Color</code>, vectors, geometry, timers, groups, abilities, floating text, lightning, extended inventory, talents, RPG integration, effects, camera/audio settings, and the Frame API.

Lua is the only JASS# backend. vJASS/JASS generation and conditional compilation for those targets are not part of the language.

## Warcraft III Reforged 3.0.x API

- [Warcraft III 3.0.0 API](docs/warcraft-3-0-0.md) — attack control, auras, ability cooldowns, and special-effect animations.
- [Warcraft III 3.0.1 API](docs/warcraft-3-0-1.md) — healing, talents, equipment, effects, and camera controls.
- [Warcraft API audit for 0.1.1](docs/warcraft-api-audit-0.1.1.en.md) — coverage verification and unconfirmed natives.
- [Object-data field constants](docs/object-data-fields.md) — ability, item, and unit field constants for generic field natives.
- [Reforged gameplay stats](docs/reforged-gameplay-stats.md) — Ability Amp, Ability Vamp, Ability Speed, Mana Efficiency, critical stats, and Resolve; unconfirmed native APIs are intentionally excluded.
- [Warcraft III handle types and control flow](docs/handle-types-and-control-flow.md) — handle hierarchy, <code>HandleId</code>, <code>break</code>, <code>continue</code>, and <code>return;</code>.
- [Classes and interfaces](docs/classes-and-interfaces.md) — class inheritance, interface inheritance/implementation, contract validation, and Lua code generation.
- [Function hooks](docs/function-hooks.md) — intercept global and native functions, call <code>original(...)</code>, and control hook ordering.

## Frame API and Lua backend

Instance fields referenced inside methods are emitted as <code>self.&lt;field&gt;</code> according to the Lua calling convention. Frame API smoke tests verify correct qualification of handle, trigger, and action fields. See the [Frame API documentation](docs/frames.md).

## Repository layout

- <code>src/JassSharp.Compiler</code> — compiler, semantic analysis, and CLI.
- <code>src/jasssharp-vscode</code> — Visual Studio Code extension.
- <code>standard-library</code> — standard library source files, including <code>Math</code>, <code>Strings</code>, and Warcraft III Frame API wrappers. See [strings](docs/strings.md), [math and operators](docs/operators-and-math.md), [2D geometry](docs/geometry.md), [timers](docs/timers.md), [unit groups](docs/groups.md), [abilities](docs/abilities.md), [frames](docs/frames.md), [colors](docs/colors.md), [floating text](docs/floating-text.md), [lightning](docs/lightning.md), [inventory and talents](docs/inventory-rpg.md), [combat and RPG stats](docs/rpg-stats.md), [special effects](docs/effects.md), and [camera/audio](docs/camera-audio.md).
- <code>samples</code> — example projects.
- <code>tests</code> — compiler smoke fixtures and runtime integration tests.
- <code>docs</code> — language and API documentation, including [string operations](docs/strings.md) and [Lua interop](docs/lua-interop.md). The language supports <code>while</code>, <code>do while</code>, <code>for</code>, and <code>foreach</code>; Lua-specific escape hatches are described in [Lua interop](docs/lua-interop.md).

## Build the compiler

Install the .NET SDK matching the target framework, then run:

~~~powershell
dotnet build "JassSharp solution.slnx" -c Release
~~~

Run the CLI through the project:

~~~powershell
dotnet run --project src/JassSharp.Compiler -- check samples/fireball.w3js
dotnet run --project src/JassSharp.Compiler -- build samples/fireball.w3js --target lua
~~~

The <code>build</code> command writes the generated Lua file to a <code>bin</code> directory next to the source file.

## Project modes

The project mode is configured by the <code>mode</code> property in the root <code>jasssharp.json</code>. If the file or the property is missing, the CLI defaults to <code>wc3</code>. New projects should set the mode explicitly.

Unknown function calls are warnings by default. This preserves compatibility with external Lua functions that are not declared in JASS#. To treat unknown calls as errors in <code>check</code>, <code>build</code>, and <code>map</code>, enable this setting:

~~~json
{
  "strictUnknownCalls": true
}
~~~

The option also applies to <code>headless</code> mode. It checks unknown function calls and unresolved method calls on objects whose types can be determined statically. Unknown identifiers and calls on objects with an unknown inferred type are diagnosed separately.

### Create a Warcraft III project — <code>wc3</code>

Recommended layout:

~~~text
MyWarcraftMap/
├── jasssharp.json
├── src/
│   └── Main.w3js
├── map/
│   ├── war3map.w3i
│   ├── war3map.doo
│   ├── war3map.w3u
│   └── ... other extracted map files
├── tools/
│   └── mpqtool.exe
├── obj/                 # generated by the compiler
└── bin/                 # generated by the compiler
~~~

Create the directories and project configuration with PowerShell:

~~~powershell
$project = "MyWarcraftMap"
New-Item -ItemType Directory -Force "$project/src", "$project/map", "$project/tools" | Out-Null

@'
{
  "mode": "wc3",
  "map": "map",
  "target": "lua",
  "entry": "src/Main.w3js",
  "mpqTool": "tools/mpqtool.exe",
  "game": ""
}
'@ | Set-Content -Encoding utf8 "$project/jasssharp.json"
~~~

Copy the **contents of the extracted map** into <code>map/</code>, including the required <code>war3map.w3i</code>, and place the MPQ packer at the path specified by <code>mpqTool</code>. Instead of a map directory, the <code>map</code> property can point to an existing <code>.w3x</code> file. Editing an existing archive requires <code>mpqcli</code> or <code>MPQEditor</code> (configure the path through <code>mpqcli</code> or <code>mpqEditor</code>, or make the tool available in <code>PATH</code>). The <code>game</code> property may remain empty: the Warcraft III executable path is only required when running a build with <code>--run</code>. Alternatively, set the <code>JASSSHARP_GAME</code> environment variable.

Minimal <code>src/Main.w3js</code>:

~~~csharp
namespace MyWarcraftMap
{
    using Warcraft3;

    void OnInit()
    {
        // Initialize map logic.
    }
}
~~~

Build from the project root:

~~~powershell
$compilerProject = "C:\path\to\JassSharp-solution\src\JassSharp.Compiler"
dotnet run --project $compilerProject -- map --project .
~~~

The result is <code>bin/JassSharpMap.w3x</code>. To launch the map after building, set <code>game</code> in the configuration and add <code>--run</code>. If <code>entry</code> is omitted, the compiler builds all <code>.w3js</code> files under <code>src/</code> and its subdirectories.

### Create a standalone project — <code>headless</code>

This mode does not require Warcraft III, a map, World Editor, or MPQ tools.

Layout:

~~~text
MyLuaProject/
├── jasssharp.json
├── src/
│   └── Main.w3js
└── bin/                 # generated by the compiler
~~~

Create the directories and <code>jasssharp.json</code>:

~~~powershell
$project = "MyLuaProject"
New-Item -ItemType Directory -Force "$project/src" | Out-Null

@'
{
  "mode": "headless",
  "target": "lua",
  "entry": "src/Main.w3js",
  "output": "bin/Main.lua"
}
'@ | Set-Content -Encoding utf8 "$project/jasssharp.json"
~~~

Example <code>src/Main.w3js</code>:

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

Build from the project root:

~~~powershell
$compilerProject = "C:\path\to\JassSharp-solution\src\JassSharp.Compiler"
dotnet run --project $compilerProject -- map --project .
~~~

The result is <code>bin/Main.lua</code>. If <code>entry</code> is omitted, the compiler processes all <code>.w3js</code> files under <code>src/</code> and its subdirectories. If <code>output</code> is omitted, the default is <code>bin/&lt;project-name&gt;.lua</code>.

In <code>headless</code> mode, Warcraft III entry points <code>config()</code> and <code>main()</code> are not generated; source files do not need to declare <code>main</code>, <code>config</code>, or <code>OnInit</code>. Ordinary functions remain available in the Lua module but are not invoked automatically. The built-in <code>Print(...)</code> is translated to Lua <code>print(...)</code>. The <code>map --run</code> command is not supported in this mode.

### Warcraft III module

The Warcraft III API is not imported implicitly in <code>headless</code> mode. To use Warcraft III types, native functions, constants, and extended members, add:

~~~csharp
using Warcraft3;
~~~

This enables compiler validation of Warcraft III symbols; it does not embed the Warcraft runtime into a standalone Lua output.

## Expression-bodied methods

Single-expression method and function bodies are supported:

~~~csharp
int Add(int a, int b) => a + b;
~~~

See [Expression-bodied methods](docs/expression-bodied-methods.md) for details and limitations.

## Arrays and foreach

Arrays declare their element type. Jagged arrays are supported:

~~~csharp
int[][] matrix = new int[][];
matrix[0] = new int[];
matrix[0][1] = 42;

foreach (var row in matrix)
{
    Print(row[0]);
}
~~~

Source-level JASS# arrays use zero-based indices; the Lua backend applies the required index adjustment. For arrays, <code>foreach</code> generates an indexed Lua loop. For Warcraft III <code>group</code> values, it uses <code>ForGroup</code> and <code>GetEnumUnit()</code>. The iteration variable can be declared with <code>var</code>.

`foreach` also supports List, Stack, Queue and Dictionary. Dictionary entries expose Key and Value. Dictionary order is unspecified.

## Visual Studio Code extension

Open a .w3js file and choose **Explorer → JASS# Symbols** to browse project declarations, type relationships and locals. See [code navigation](docs/wiki/en/tooling-and-tests.md#symbol-explorer).

Use F12 for definitions, Shift+F12 for references and Show Call Hierarchy for callers and callees. F2 renames local variables and parameters after conflict checks.

The extension source is in <code>src/jasssharp-vscode</code>.

~~~powershell
cd src/jasssharp-vscode
npm.cmd install
npm.cmd run compile
npm.cmd run package
~~~

Install the generated VSIX through **Extensions → … → Install from VSIX…**.

Main settings:

- <code>jasssharp.compilerPath</code> — path to <code>jasssharp.exe</code> or <code>jasssharp.dll</code>; an empty value searches <code>PATH</code>.
- <code>jasssharp.projectFile</code> — project configuration file name or path; defaults to <code>jasssharp.json</code>.
- <code>jasssharp.gamePath</code> — Warcraft III executable path for <code>wc3</code> operations.
- <code>jasssharp.editorPath</code> — World Editor executable path.
- <code>jasssharp.mpqToolPath</code> — path to an MPQ tool.

The extension diagnoses saved files and provides completion, hover, semantic highlighting, and formatting. Opening braces are moved to the Allman (C#) style when <code>{</code> is typed; **Format Document** applies the style to the entire file. **Build Lua** is available in both <code>wc3</code> and <code>headless</code> projects.

## Tests

Run compiler smoke scenarios from the repository root:

~~~powershell
./tests/run-smoke.ps1
~~~

The script builds the compiler and checks semantic errors, operators, headless mode without Warcraft entry points, arrays, <code>foreach</code>, expression-bodied methods, and standard-library game modules. The compiler unit-test project is located at <code>tests/JassSharp.Compiler.Tests</code>; run it with:

~~~powershell
dotnet test tests/JassSharp.Compiler.Tests/JassSharp.Compiler.Tests.csproj -c Release
~~~

The extension is tested with <code>npm test</code> and packaged with <code>npm run package</code>.

A separate Linux CI job executes generated Lua with Lua 5.3 and verifies actual hook-chain behavior, including cross-module ordering, early returns, native delegation, and one-time finalization. Runtime tests also cover Unicode indexing and overlapping matches in <code>Strings.LastIndexOf</code>. Run this locally with <code>bash ./tests/run-lua-runtime-smoke.sh</code> when the .NET SDK and Lua 5.3 are installed.

## Destructors and resource cleanup

A class can declare a destructor using C#-style syntax:

~~~csharp
public class TemporaryResource
{
    public TemporaryResource()
    {
    }

    ~TemporaryResource()
    {
        // Release Warcraft III resources.
    }
}

public void Example()
{
    TemporaryResource resource = new TemporaryResource();
    resource.Dispose();
}
~~~

A JASS# destructor is an **explicit cleanup mechanism**, not a CLR finalizer: the Lua/Warcraft III garbage collector does not invoke it automatically. The compiler translates <code>~TemporaryResource()</code> into an ordinary instance method named <code>Dispose()</code>, which must be called explicitly. A destructor takes no arguments, returns no value, and cannot be <code>static</code>, <code>public</code>, or <code>private</code>. A class cannot declare both <code>~TypeName()</code> and a separate <code>Dispose()</code> method. Calling <code>Dispose()</code> more than once executes the destructor body again; classes that require idempotent cleanup must guard repeated calls themselves.

## Numeric literals and bitwise operations

Integer literals support decimal and hexadecimal notation: <code>42</code>, <code>0x2A</code>, <code>0xFFFFFFFF</code>. Hexadecimal literals have type <code>int</code> and are interpreted as 32-bit two's-complement values: <code>0xFFFFFFFF</code> is <code>-1</code>, and <code>0x80000000</code> is <code>int.MinValue</code>. Hex values above <code>0xFFFFFFFF</code> and positive decimal integer literals above <code>int.MaxValue</code> are rejected by type checking. The literal <code>-2147483648</code> is supported as the minimum <code>int</code> value. <code>float</code> literals are checked for overflow and for loss of a non-zero value when converted to 32-bit float.

The following bitwise operations are available for <code>int</code>:

- <code>a &lt;&lt; n</code> — left shift.
- <code>a &gt;&gt; n</code> — logical right shift with zero fill.
- <code>a &amp; b</code> — bitwise AND.
- <code>a ^ b</code> — bitwise XOR.
- <code>a | b</code> — bitwise OR.

Compound assignments <code>&lt;&lt;=</code>, <code>&gt;&gt;=</code>, <code>&amp;=</code>, <code>^=</code>, and <code>|=</code> are supported. Both operands must be <code>int</code>; implicit conversion from <code>float</code> to <code>int</code> is not performed.

Operator precedence, from highest to lowest: shifts, relational comparisons, equality, <code>&amp;</code>, <code>^</code>, <code>|</code>, logical <code>&amp;&amp;</code>, logical <code>||</code>. Binary operators at the same precedence level associate from left to right. A shift with a negative bit count reverses direction; shifting by 32 bits or more produces zero.

The Lua backend uses Lua 5.3 native bitwise operators. JASS# <code>^</code> is translated to Lua <code>~</code>, because Lua reserves <code>^</code> for exponentiation. Generated code does not use <code>bit32</code> or third-party libraries. Integer arithmetic wraps modulo 2³². Bitwise operations require integer operands; the compiler does not rely on implicit runtime conversion from float to integer. JASS# semantics target the 32-bit integers used by Warcraft III Reforged, not the standard 64-bit integer configuration of Lua 5.3.
