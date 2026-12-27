#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
COMPILER="$ROOT/src/JassSharp.Compiler/JassSharp.Compiler.csproj"
LUA_BIN=""

if command -v lua5.3 >/dev/null 2>&1; then
    LUA_BIN="$(command -v lua5.3)"
elif command -v lua >/dev/null 2>&1; then
    LUA_BIN="$(command -v lua)"
else
    echo "Lua 5.3 runtime was not found." >&2
    exit 1
fi

dotnet build "$COMPILER" --configuration Release

dotnet run --configuration Release --no-build --project "$COMPILER" -- \
    build "$ROOT/tests/fixtures/FunctionHooksSmoke.w3js" --target lua
"$LUA_BIN" "$ROOT/tests/lua/function-hooks-single.lua" \
    "$ROOT/tests/fixtures/bin/FunctionHooksSmoke.lua"

dotnet run --configuration Release --no-build --project "$COMPILER" -- \
    map --project "$ROOT/tests/fixtures/FunctionHooksModules"
"$LUA_BIN" "$ROOT/tests/lua/function-hooks-modules.lua" \
    "$ROOT/tests/fixtures/FunctionHooksModules/bin/FunctionHooksModules.lua"

dotnet run --configuration Release --no-build --project "$COMPILER" -- \
    build "$ROOT/tests/fixtures/StringsApiSmoke.w3js" --target lua
"$LUA_BIN" "$ROOT/tests/lua/strings-runtime.lua" \
    "$ROOT/tests/fixtures/bin/StringsApiSmoke.lua"

dotnet run --configuration Release --no-build --project "$COMPILER" -- \
    build "$ROOT/tests/fixtures/MathGeometryApiSmoke.w3js" --target lua
"$LUA_BIN" "$ROOT/tests/lua/math-geometry-runtime.lua" \
    "$ROOT/tests/fixtures/bin/MathGeometryApiSmoke.lua"

dotnet run --configuration Release --no-build --project "$COMPILER" -- \
    map --project "$ROOT/tests/fixtures/NamespaceTypeCollisions"
"$LUA_BIN" "$ROOT/tests/lua/namespace-class-collisions.lua" \
    "$ROOT/tests/fixtures/NamespaceTypeCollisions/bin/NamespaceTypeCollisions.lua"

dotnet run --configuration Release --no-build --project "$COMPILER" -- map --project "$ROOT/samples/portable"
"$LUA_BIN" "$ROOT/tests/lua/portable.lua" "$ROOT/samples/portable/bin/Simulation.lua"

dotnet run --configuration Release --no-build --project "$COMPILER" -- map --project "$ROOT/samples/telemetry"
"$LUA_BIN" "$ROOT/samples/telemetry/run.lua" "$ROOT/samples/telemetry/bin/Telemetry.lua"

dotnet run --configuration Release --no-build --project "$COMPILER" -- map --project "$ROOT/samples/overloads"
"$LUA_BIN" "$ROOT/samples/overloads/run.lua" "$ROOT/samples/overloads/bin/Overloads.lua"

dotnet run --configuration Release --no-build --project "$COMPILER" -- map --project "$ROOT/samples/constexpr"
"$LUA_BIN" "$ROOT/samples/constexpr/run.lua" "$ROOT/samples/constexpr/bin/Rules.lua"

dotnet run --configuration Release --no-build --project "$COMPILER" -- map --project "$ROOT/samples/extensions"
"$LUA_BIN" "$ROOT/samples/extensions/run.lua" "$ROOT/samples/extensions/bin/Effects.lua"

dotnet run --configuration Release --no-build --project "$COMPILER" -- map --project "$ROOT/samples/collections"
"$LUA_BIN" "$ROOT/samples/collections/run.lua" "$ROOT/samples/collections/bin/Loadout.lua"

dotnet run --configuration Release --no-build --project "$COMPILER" -- map --project "$ROOT/samples/initializers"
"$LUA_BIN" "$ROOT/samples/initializers/run.lua" "$ROOT/samples/initializers/bin/Heroes.lua"

dotnet run --configuration Release --no-build --project "$COMPILER" -- map --project "$ROOT/samples/structs"
"$LUA_BIN" "$ROOT/samples/structs/run.lua" "$ROOT/samples/structs/bin/Tiles.lua"

dotnet run --configuration Release --no-build --project "$COMPILER" -- map --project "$ROOT/samples/generics"
"$LUA_BIN" "$ROOT/samples/generics/run.lua" "$ROOT/samples/generics/bin/Generics.lua"

dotnet run --configuration Release --no-build --project "$COMPILER" -- build "$ROOT/samples/FrameEventsDemo.w3js"
"$LUA_BIN" "$ROOT/tests/lua/warcraft-events.lua" "$ROOT/samples/bin/FrameEventsDemo.lua"

OBJECTS="$ROOT/samples/objects"
dotnet run --configuration Release --no-build --project "$COMPILER" -- objects "$OBJECTS"
for ext in w3u w3t w3a; do
    test -s "$OBJECTS/bin/objects/war3map.$ext"
done
dotnet run --configuration Release --no-build --project "$COMPILER" -- build "$OBJECTS/src/Example.w3js"
"$LUA_BIN" "$ROOT/tests/lua/object-data.lua" "$OBJECTS/src/bin/Example.lua"
dotnet run --configuration Release --no-build --project "$COMPILER" -- symbols "$OBJECTS/src/Example.w3js" --project "$OBJECTS" | grep -q '"id":"h001"'

bash "$ROOT/tests/object-map-smoke.sh"

echo "All JASS# Lua runtime integration checks passed."
