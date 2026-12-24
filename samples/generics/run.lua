local host = setmetatable({}, { __index = _G })
assert(loadfile(arg[1] or "samples/generics/bin/Generics.lua", "t", host))()
assert(not rawget(host, "main") and not rawget(host, "config"))

local messages = {}
host.Publish(function(key, value)
    messages[#messages + 1] = key .. "=" .. value
end)
assert(table.concat(messages, ",") == "Room=20,Floor=-1")
assert(host.ReadFlag() == false)
assert(host.ParseReading(0).IsSuccess and host.ParseReading(0):ValueOr(9) == 0)
assert(host.ParseReading(-2).Error == "Negative reading")

local count = 0
local state = host.Observe(function(before, after)
    count = count + 1
    assert(before == 0 and after == 7)
end)
state.Value = 7
state.Value = 7
assert(count == 1 and state.Value == 7)

local pool = host.CreatePool(2)
local a, b, c = pool:Rent(), pool:Rent(), pool:Rent()
assert(a ~= b and pool.Count == 0)
a.Number = 42
assert(not pool:Return(nil))
assert(pool:Return(a) and not pool:Return(a))
assert(pool:Return(b) and not pool:Return(c) and pool.Count == 2)
assert(pool:Rent() == b and pool:Rent().Number == 42)
assert(pool:Return(a))
pool:Clear()
assert(pool.Count == 0 and pool:Rent() ~= a)
local disabled = host.CreatePool(-1)
assert(disabled.Capacity == 0 and not disabled:Return(a))
print("Generic classes, signals, observable values, results and pooling passed.")
