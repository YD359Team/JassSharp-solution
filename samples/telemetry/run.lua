-- Run from the repository root after building samples/telemetry.
local path = arg[1] or "samples/telemetry/bin/Telemetry.lua"
local host = setmetatable({}, { __index = _G })
assert(loadfile(path, "t", host))()
for _, name in ipairs({ "main", "config", "OnInit", "BJDebugMsg", "CreateUnit" }) do
    assert(rawget(host, name) == nil, "Unexpected Warcraft global: " .. name)
end

local alerts = {}
local watch = host.Watch(host.Above(75), function(value)
    alerts[#alerts + 1] = value
end)
for _, value in ipairs({ 70, 75, 80, 90, 75, 78 }) do watch(value) end
assert(#alerts == 2 and alerts[1] == 80 and alerts[2] == 78)

-- The host can also supply both callbacks. Closures have independent state.
local low = host.Watch(function(value) return value < 20 end, function(value)
    alerts[#alerts + 1] = value
end)
low(10)
watch(95)
assert(#alerts == 3 and alerts[3] == 10)
print("Threshold crossings: " .. table.concat(alerts, ", "))
