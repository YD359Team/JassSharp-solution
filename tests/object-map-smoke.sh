#!/usr/bin/env bash
# Exercise staging and the MPQ CLI contract with a ZIP stand-in on Linux.
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
project="$(mktemp -d)"
trap 'rm -rf "$project"' EXIT
cp -R "$root/samples/objects/src" "$project/src"
mkdir "$project/map"
cd "$project"

compiler() {
    dotnet "$root/src/JassSharp.Compiler/bin/Release/net11.0/JassSharp.Compiler.dll" "$@"
}

cat >pack.py <<'PY'
#!/usr/bin/env python3
from pathlib import Path
import sys
import zipfile

op, a, b, *args = sys.argv[1:]
if op == "new":
    with zipfile.ZipFile(b, "w") as archive:
        for path in Path(a).iterdir():
            archive.write(path, path.name)
elif op == "extract":
    assert args[0] == "--output"
    with zipfile.ZipFile(a) as archive:
        if b not in archive.namelist():
            sys.exit(1)
        (Path(args[1]) / b).write_bytes(archive.read(b))
elif op == "add":
    assert args[0] == "--path"
    with zipfile.ZipFile(a) as archive:
        members = {n: archive.read(n) for n in archive.namelist()}
    members[args[1]] = Path(b).read_bytes()
    with zipfile.ZipFile(a, "w") as archive:
        for name, data in members.items():
            archive.writestr(name, data)
else:
    sys.exit(2)
PY
chmod +x pack.py
python3 - <<'PY'
from pathlib import Path
Path("map/war3map.w3i").write_bytes(bytes([28]) + bytes(255))
# Existing custom unit with an unrelated field.
Path("map/war3map.w3u").write_bytes(bytes.fromhex(
    "02000000 00000000 01000000 68666F6F 68303031 01000000 75666F6F 00000000 20030000 00000000"))
PY
sha256sum map/* > original.sha
echo '{"map":"map","entry":"src/Example.w3js","mpqTool":"pack.py"}' > jasssharp.json
compiler map --project .
sha256sum -c original.sha
test ! -e map/war3map.w3a
test ! -e map/war3map.lua
mv bin/JassSharpMap.w3x base.w3x
sha256sum base.w3x > base.sha
echo '{"map":"base.w3x","entry":"src/Example.w3js","mpqcli":"pack.py"}' > jasssharp.json
compiler map --project .
sha256sum -c base.sha
python3 - <<'PY'
import zipfile
with zipfile.ZipFile("base.w3x") as source, zipfile.ZipFile("bin/JassSharpMap.w3x") as result:
    for ext in ["w3u", "w3a", "w3t"]:
        name = "war3map." + ext
        assert source.read(name) == result.read(name)
    data = result.read("war3map.w3u")
    assert b"ufoo" in data and b"uhpm" in data and "Страж".encode() in data
PY
compiler catalog map/war3map.w3u > Catalog.w3js
grep -q "const int Id_h001 = 'h001'" Catalog.w3js
echo "Object staging and archive contract passed."
compiler objects pack map export.w3o
compiler objects split export.w3o extracted
cmp map/war3map.w3u extracted/war3map.w3u
if compiler objects pack map export.w3o; then exit 1; fi
if compiler objects split export.w3o extracted; then exit 1; fi
echo "W3O round trip and overwrite guards passed."

# A small, synthetic editor table. Only abilities opt in to SLK validation.
cat >Abilities.slk <<'SLK'
ID;PWXL;N;E
C;X1;Y1;K"ID"
C;X2;K"type"
C;X3;K"repeat"
C;X1;Y2;K"anam"
C;X2;K"string"
C;X3;K0
C;X1;Y3;K"alev"
C;X2;K"int"
C;X3;K0
C;X1;Y4;K"amcs"
C;X2;K"int"
C;X3;K4
C;X1;Y5;K"acdn"
C;X2;K"unreal"
C;X3;K4
E
SLK
echo '{"map":"map","entry":"src/Example.w3js","mpqTool":"pack.py","objectMetadata":{"Ability":"Abilities.slk"}}' > jasssharp.json
compiler objects .
compiler check src/MapUnits.w3js
compiler map --project .
sha256sum bin/objects/* bin/JassSharpMap.w3x > valid.sha
sed -i "s/Cooldown(6.0, 1)/Real('acdn', 6.0, 1)/" src/MapUnits.w3js
reject_field() {
    if compiler "$@" > diagnostic.txt 2>&1; then
        echo "Expected metadata rejection for $*"; exit 1
    fi
    grep -F 'expects Unreal' diagnostic.txt || { cat diagnostic.txt; exit 1; }
}
# Completion must remain available even while the source contains an invalid field.
compiler objects fields . Ability AHbz > fields.json
python3 - <<'CHECK'
import json
from pathlib import Path
hints = {x["id"]: x for x in json.loads(Path("fields.json").read_text())}
assert hints["acdn"]["storage"] == "Unreal" and hints["acdn"]["leveled"]
assert not hints["alev"]["leveled"]
CHECK
reject_field check src/MapUnits.w3js
reject_field build src/Example.w3js
reject_field objects .
reject_field map --project .
sha256sum -c valid.sha
echo "SLK field validation and output preservation passed."
