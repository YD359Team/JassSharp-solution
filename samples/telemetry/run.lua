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

local gauge = host.Gauge.new(12)
assert(gauge.Initial == 12 and gauge.Changes == 0 and gauge.Delta == 0)
assert(gauge.Name == "" and gauge.Enabled == false and gauge.Paused == true)
gauge.Name, gauge.Enabled = "Room", true
assert(gauge.Name == "Room" and gauge.Paused == false)
assert(not pcall(function() gauge.Delta = 5 end))
local values = {}
local binding = host.BindGauge(gauge, function(value)
    values[#values + 1] = value
    gauge:RefreshAll() -- the same binding must not recursively update itself
end)
assert(not binding:IsDisposed() and #values == 1 and values[1] == 12)
gauge.Value = 12
gauge.PropertyChanged("Unrelated")
assert(#values == 1)
local reads = 0
host.Calibrate(function()
    reads = reads + 1
    return gauge
end, 13)
assert(reads == 1 and gauge.Value == 25 and gauge.Delta == 13 and gauge.Changes == 1)
gauge:RefreshAll()
assert(#values == 3 and values[2] == 25 and values[3] == 25)
binding:Dispose()
binding:Dispose()
assert(binding:IsDisposed() and #gauge.PropertyChanged.handlers == 0)
gauge:SetValue(30)
binding:Refresh()
assert(#values == 3)
gauge.Value = 32
assert(gauge.Changes == 3 and gauge.Value == 32 and #values == 3)
assert(host.Gauge.new(0).Name == "")
print("Portable property binding checks passed.")
