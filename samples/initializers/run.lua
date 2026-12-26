local path = arg[1] or "samples/initializers/bin/Heroes.lua"
local host = setmetatable({}, { __index = _G })
assert(loadfile(path, "t", host))()

local scout = host.Create(7)
assert(scout.Id == 7 and scout.Name == "Scout" and scout.MainHand.Damage == 18)
assert(scout.MainHand.Scale(scout.MainHand.Damage) == 36)
assert(scout.MaxHealth == 120 and scout.Health == 120, "custom setter did not see the earlier write")

local calls, order = 0, {}
local create = host.Hero.new
host.Hero.new = function(id)
    table.insert(order, "constructor")
    return create(id)
end
local hero = host.Roll(function()
    calls = calls + 1
    table.insert(order, tostring(calls))
    return calls
end)
assert(table.concat(order, ",") == "1,constructor,2,3,4")
assert(hero.Id == 1 and hero.MaxHealth == 2 and hero.Health == 2 and hero.MainHand.Damage == 4)
assert(hero.MainHand ~= scout.MainHand)
print("Object initializer order, nested objects and property setters passed.")
