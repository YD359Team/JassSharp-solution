local path = arg[1] or "samples/overloads/bin/Overloads.lua"
local host = setmetatable({}, { __index = _G })
assert(loadfile(path, "t", host))()
-- Verify both the exported function and the absence of calls on the hot path.
local square = host.Square
assert(square(5) == 25)
host.Square = function() error("numeric helper was not inlined") end
assert(host.DistanceSquared(3, 4) == 25)
host.Square = square
local reads = 0
assert(host.ReadSquared(function() reads = reads + 1 return 6 end) == 36)
assert(reads == 1 and host.IgnoreSquare(7) == 42)
print("Arithmetic inlining, single evaluation and discarded returns passed.")
local meter = host.DefaultMeter()
assert(meter.Value == 10 and meter.Steps == 2)
meter:Publish(3)
assert(meter.Steps == 5, "lost or duplicated constructor subscription")
meter:Stop()
meter:Publish(4)
assert(meter.Steps == 5, "overloaded method group did not unsubscribe")
local adjusted = host.AdjustedMeter()
assert(adjusted.Value == 22 and adjusted.Steps == 1)
assert(host.Total(meter) == 26 and host.Scaled(meter) == 34.5)
assert(host.CountMissing() == 0)
assert(not rawget(host, "__list_indexof"))
print("Static overload resolution, constructor chaining and collection helpers passed.")
