# Getting started

## Requirements

- .NET SDK 11.0.
- Warcraft III Reforged and World Editor are required only to build and run maps.
- An MPQ tool is required only to package a map.
- Visual Studio Code is optional and provides editor integration.

## Get the compiler

~~~powershell
git clone https://github.com/YD359Team/JassSharp-solution.git
cd JassSharp-solution
dotnet build "JassSharp solution.slnx" -c Release
~~~

Run the CLI through the compiler project:

~~~powershell
dotnet run --project src/JassSharp.Compiler -- --help
~~~

## Warcraft III project

Recommended layout:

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

Minimal jasssharp.json:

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

Minimal source file:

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

Build the map:

~~~powershell
dotnet run --project src/JassSharp.Compiler -- map --project .
~~~

The default output is bin/JassSharpMap.w3x. To launch the map after building, set the game path in the game property or through the JASSSHARP_GAME environment variable, then pass --run.

The map property can point to an extracted map directory or an existing .w3x file. Packaging requires an MPQ packer; modifying an existing archive may require mpqcli or MPQEditor.

## Standalone Lua project

The headless mode does not require Warcraft III, a map, World Editor, or MPQ tools.

~~~text
MyLuaProject/
├── jasssharp.json
├── src/
│   └── Main.w3js
└── bin/
~~~

Configuration:

~~~json
{
  "mode": "headless",
  "target": "lua",
  "entry": "src/Main.w3js",
  "output": "bin/Main.lua"
}
~~~

Source file:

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

Build:

~~~powershell
dotnet run --project src/JassSharp.Compiler -- map --project .
~~~

Headless mode does not generate Warcraft entry points main() and config(). Functions remain in the Lua module but are not invoked automatically. Print(...) is translated to Lua print(...).

To use Warcraft API types and symbols in a headless project, add using Warcraft3;. This enables symbol validation but does not provide the Warcraft runtime in standalone Lua output.

## Check and build individual files

~~~powershell
dotnet run --project src/JassSharp.Compiler -- check samples/fireball.w3js
dotnet run --project src/JassSharp.Compiler -- build samples/fireball.w3js --target lua
~~~

The check command performs semantic validation. The build command generates Lua next to the source file, under bin.

## Strict validation of unknown calls

Unknown functions are warnings by default, allowing calls to external Lua functions. To make unknown calls errors, add this to jasssharp.json:

~~~json
{
  "strictUnknownCalls": true
}
~~~

The option applies to both wc3 and headless modes. It checks unknown functions and methods on objects with a statically known type.
