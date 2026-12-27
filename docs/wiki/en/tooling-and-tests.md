# Tooling and tests

## CLI

Main commands:

~~~powershell
dotnet run --project src/JassSharp.Compiler -- check path/to/File.w3js
dotnet run --project src/JassSharp.Compiler -- build path/to/File.w3js --target lua
dotnet run --project src/JassSharp.Compiler -- map --project path/to/Project
dotnet run --project src/JassSharp.Compiler -- objects samples/objects
dotnet run --project src/JassSharp.Compiler -- catalog samples/objects/bin/objects/war3map.w3u
dotnet run --project src/JassSharp.Compiler -- objects pack samples/objects/bin/objects objects.w3o
dotnet run --project src/JassSharp.Compiler -- objects split objects.w3o extracted
~~~

- check — syntax and semantic validation.
- build — generate Lua for an individual source file.
- map — build a Warcraft III or standalone project using jasssharp.json.

For a Warcraft III project, --run can launch the game if its path is configured. Headless projects do not support map --run.

## Project configuration

Main jasssharp.json properties:

| Property | Purpose |
|---|---|
| mode | wc3 or headless; defaults to wc3 |
| target | Output target; currently lua |
| entry | Main source file; if omitted, the src directory is processed |
| output | Lua output path for a headless project |
| map | Extracted map directory or .w3x file |
| newObjectFiles | Known absent archive members that may be created after extraction fails |
| mpqTool | MPQ packer used to package a map |
| game | Warcraft III path for --run |
| strictUnknownCalls | Treat unknown calls as errors |

Paths can be relative to the project directory. Do not configure game in a headless project.

## Visual Studio Code

The extension source is in src/jasssharp-vscode.

~~~powershell
cd src/jasssharp-vscode
npm.cmd ci
npm.cmd test
npm.cmd run package
~~~

Settings:

- jasssharp.compilerPath — path to jasssharp.exe or jasssharp.dll; an empty value searches PATH.
- jasssharp.projectFile — name or path of jasssharp.json.
- jasssharp.gamePath — Warcraft III executable path.
- jasssharp.editorPath — World Editor executable path.
- jasssharp.mpqToolPath — MPQ tool path.

The extension provides syntax highlighting, IntelliSense, hover, diagnostics for saved files, semantic highlighting, Allman formatting, Lua/map build commands, and map launch commands.

### Module and property completion

Inside a namespace, type `using` followed by a space or press **Ctrl+Space** after a partial name. Project namespaces appear first, followed by built-in modules. The current module and existing imports are omitted. Type `using Warcraft3.` to see submodules such as `Warcraft3.Units`. Choosing a module replaces the entire path and inserts a missing semicolon.

The extension builds the standard module catalog from library sources during packaging. Project namespaces come from the symbol explorer index. Completion works without starting the compiler or saving an unfinished import.

In an [object initializer](language-reference.md#object-initializers), press **Ctrl+Space** after `{` or a comma. For project classes, including imported classes, the list accounts for inherited members, setter visibility and earlier assignments. Choosing a member inserts `=` when needed.

When you type `new(`, the extension looks for constructor signatures in the current file. For `Gear gear = new() { }`, local assignments and `return new() { }`, it uses the declared type for member completion.

### Documentation in IntelliSense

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

The editor recognizes `summary`, `remarks`, `param`, `typeparam`, `returns`, `value`, `see cref`, `paramref`, `c` and `code`. Content is displayed as plain text. A trailing comment never describes the next declaration.

### Symbol explorer

1. Open a .w3js file and expand **JASS# Symbols** in Explorer or run **JASS#: Show Symbols** in the Command Palette.
2. Expand a namespace and select a class, field or method to open its declaration. Expand a method to see its parameters and locals, including loop variables.
3. Use **Base types** and **Derived types** to navigate parents, subclasses and interface implementations. Place the cursor on a type declaration and run **Show Type Hierarchy** to follow multiple levels.
4. For the current file, use **Outline**, breadcrumbs or Ctrl+Shift+O. These include unsaved edits.

The view indexes .w3js files under the active src directory. Outside src it uses the workspace folder, excluding nested src projects. Standalone files have a single-file outline. Refresh clears the index.

The index reads source text without launching the CLI. It skips ambiguous links and types without source. The declaration `var x = new T()` shows T. Other inferred types may appear as var. The tree lists declarations and does not display runtime values.

### Navigation and rename

| Action | Command |
|---|---|
| Go to Definition | F12 |
| Find All References | Shift+F12 |
| Inspect callers and callees | Show Call Hierarchy |
| Rename a local variable or parameter | F2 |

Click a reference count above a method or function to see uses. Disable counts with `"jasssharp.referencesCodeLens": false`. Methods resolve through the receiver’s static type and its base types. The graph includes direct calls. Indirect delegate calls, complex chains, interpolation and embedded Lua can be missed.

F2 operates within one function or method and checks names, block scopes and loop scopes. Shadowing, conflicting names, block lambdas, interpolation and embedded Lua prevent automatic edits. For fields, methods and types review references and edit manually.

## Compiler tests

Unit tests:

~~~powershell
dotnet test tests/JassSharp.Compiler.Tests/JassSharp.Compiler.Tests.csproj -c Release
~~~

Smoke tests:

~~~powershell
./tests/run-smoke.ps1
~~~

The smoke suite checks valid and invalid programs, type diagnostics, namespaces, interfaces, hooks, collections, Warcraft API, standard libraries, and Lua code generation.

Lua runtime integration tests run on Linux with Lua 5.3:

~~~bash
bash ./tests/run-lua-runtime-smoke.sh
~~~

This suite executes generated Lua and verifies hook-chain and string-function behavior, rather than only checking for expected output fragments.

## CI and releases

The .github/workflows/release.yml workflow runs on pushes, pull requests, and Git tags. It runs compiler unit/smoke tests, Lua runtime integration tests, VS Code extension tests, VSIX packaging, and compiler publishing.

A release is created by pushing a v<Version> Git tag. The version must match Version.props; release notes are extracted from the corresponding CHANGELOG.md section. After CI passes, the compiler archive and VSIX are attached to the GitHub Release.

To release from `master`, push a commit whose entire message is `Release JASS# v<Version>` using the version from `Version.props`. After validation, CI tags the tested commit and publishes its assets. A tag pointing to a different commit blocks publication.

## Troubleshooting

1. Run check first to separate syntax and semantic errors from map packaging errors.
2. Build an individual Lua file and inspect the output under bin.
3. For runtime issues, inspect the generated Lua in Warcraft III or run a suitable test under Lua 5.3.
4. For unknown native functions, verify the signature in common.j for the target game version. Do not add hidden APIs without testing them in the client.
5. When changing the compiler, add a regression test before updating the documentation.
