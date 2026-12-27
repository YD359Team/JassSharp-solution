local path = arg[1] or "samples/collections/bin/Loadout.lua"
local host = setmetatable({}, { __index = _G })
assert(loadfile(path, "t", host))()
local a, b = host.Starter(), host.Starter()
assert(a.Items[1].Name == "Bow" and a.Items[2].Power == 3)
assert(a.Items ~= b.Items and a.Bonuses ~= b.Bonuses)
assert(host.TotalPower() == 19)
assert(host.TurnOrder() == 25)
assert(host.EmptySlot())
local calls = 0
local function nextRoll()
    calls = calls + 1
    return calls, 999
end
assert(host.Brackets(nextRoll) == 29 and calls == 2)
calls = 0
assert(host.Sequence(nextRoll) == 124 and calls == 4)
calls = 0
assert(host.Last(nextRoll) == 2 and calls == 2)
local ok, message = pcall(host.Duplicate)
assert(not ok and message:find("same key", 1, true))
print("Collection initializers, contextual new, ordered rolls and duplicate keys passed.")
