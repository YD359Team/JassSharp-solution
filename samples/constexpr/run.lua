local path = arg[1] or "samples/constexpr/bin/Rules.lua"
local host = setmetatable({}, { __index = _G })
assert(loadfile(path, "t", host))()
assert(math.abs(host.Radians(90.0) - math.pi / 2) < 1e-12)
assert(math.abs(host.FixedAngle() - math.pi) < 1e-12 and host.Midpoint() == 10)
assert(host.BuffTicks(4) == 128)
assert(host.Flag(4) == 16)
host.Ticks = function() error("unexpected runtime evaluation") end
host.Flag = host.Ticks
assert(host.ReadyAt(10) == 106)
assert(host.GracePeriod() == 64)
assert(host.DisableMask() == 18)
assert(not pcall(host.BuffTicks, 3), "dynamic arguments must keep the Lua call")
print("Constexpr values, nested calls and dynamic arguments passed.")
