dofile(assert(arg[1]))
assert(main == nil and config == nil and CreateUnit == nil)
assert(Simulation.FirstRoll(1) == 48271)
assert(Simulation.FirstRoll(2) == 96542)
assert(Simulation.FirstRoll(2147483646) == 2147435376)
assert(Simulation.FirstRoll(44488) == 2147480248)
assert(Simulation.FirstRoll(1) == 48271)
assert(not Simulation.CanCast(-1))
assert(not Simulation.CanCast(2.99))
assert(Simulation.CanCast(3))
assert(Simulation.CanCast(5))
assert(Simulation.PoisonTicks(1.25) == 3)
assert(Simulation.PoisonTicks(0.2) == 0)
assert(Simulation.Loot(1) == 3)
assert(Simulation.Loot(2) == 2)
assert(Simulation.InCone(3, 3) and not Simulation.InCone(3, 4))
assert(not Simulation.InCone(-1, 0) and not Simulation.InCone(6, 0))
assert(Simulation.Hit(5, 1) and not Simulation.Hit(5, 1.01))
assert(Simulation.Hit(11, 0) and not Simulation.Hit(12, 0))
assert(Simulation.Lead(0, 0, 4) == 3)
assert(Simulation.Lead(0, 3, 5) == 3)
assert(Simulation.Lead(2, 0, 5) == 4)
assert(Simulation.Lead(-3, 0, 3) == 2)
assert(Simulation.Lead(3, 0, 3) == -1)
assert(Simulation.Lead(0, 6, 5) == -1)
assert(Simulation.Damage(false) == 75)
assert(Simulation.Damage(true) == 140)
assert(Simulation.Fade(-1, 2) == 20)
assert(Simulation.Fade(0.5, 2) == 25)
assert(Simulation.Fade(1, 2) == 60)
assert(Simulation.Fade(1.5, 2) == 95)
assert(Simulation.Fade(5, 2) == 100)
assert(Simulation.Fade(0, 0) == 100)
assert(Simulation.Reward(1, true) == -1)
assert(Simulation.Reward(1, false) == 1)
assert(Simulation.Reward(40000, false) == 2)
assert(Simulation.Strike(0.49) == 0 and Simulation.Strike(0.5) == 40)
local phase = Simulation.AttackPhases()
assert(phase:Current() == 0 and phase:Previous() == 0)
assert(not phase:Allow(0, 0) and not phase:Allow(0, 1))
phase:Advance(1.5)
phase:Advance(-1)
assert(not phase:TryChange(2) and phase:Elapsed() == 1.5)
assert(phase:CanChange(1) and phase:TryChange(1))
assert(phase:Elapsed() == 0 and not phase:CanChange(0))
assert(phase:TryChange(2) and phase:Previous() == 1 and phase:Current() == 2)

local signal, calls, later = Simulation.HitSignal(), {}, nil
signal:Once(function(n)
    table.insert(calls, n)
    assert(signal:Unsubscribe(later))
    signal:Subscribe(function(v) table.insert(calls, v * 10) end)
    signal:Emit(n + 1)
end)
later = signal:Subscribe(function() error("cancelled listener fired") end)
signal:Subscribe(function(n) table.insert(calls, n + 100) end)
signal:Emit(1)
assert(table.concat(calls, ",") == "1,102,20,101")
assert(not signal:Unsubscribe(later))
signal:Emit(3)
assert(table.concat(calls, ",") == "1,102,20,101,103,30")
signal:Clear()
signal:Subscribe(function() signal:Clear() end)
signal:Subscribe(function() error("cleared listener fired") end)
signal:Emit(4)
signal:Emit(5)
assert(#calls == 6)
local clock, count, one = Simulation.Clock(), 0, 0
assert(clock:Every(0, function() end) == 0)
assert(clock:After(-1, function() end) == 0)
local timer = clock:Every(0.5, function(n) count = count + n end)
local cancelled
clock:After(0.25, function(n)
    assert(clock:Cancel(cancelled))
    one = one + n
    clock:After(0, function() one = one + 10 end)
    clock:Advance(50)
end)
cancelled = clock:After(0.25, function() error("cancelled timer") end)
clock:Advance(1.25)
assert(count == 2 and one == 1)
clock:Advance(0.25)
assert(count == 3 and one == 11)
assert(clock:Cancel(timer) and not clock:Cancel(timer))
clock:Advance(1)
assert(count == 3)
clock:After(0, function() clock:Clear() end)
clock:Every(1, function() error("cleared timer") end)
clock:Advance(2)

assert(Simulation.PoisonDamage(0.49) == 0 and Simulation.PoisonDamage(10) == 60)
local effects, ticks = Simulation.Statuses(), 0
local function tick(id, stacks, n)
    assert(id == 3 and stacks == 2)
    ticks = ticks + n
end
assert(effects:Apply(3, 2, 2, 0.5) == 1)
effects:Advance(0.25, tick)
assert(effects:Apply(3, 1.25, 2, 0.5) == 2)
assert(effects:Apply(3, 1.25, 2, 0.5) == 2)
assert(effects:Apply(3, -1, 2, 0.5) == 0 and effects:Stacks(3) == 2)
effects:Advance(0.25, tick)
assert(ticks == 1 and effects:Remaining(3) == 1)
effects:Advance(5, tick)
assert(ticks == 3 and effects:Stacks(3) == 0)
effects:Apply(4, 1, 1, 0.5)
effects:Advance(1, function() effects:Apply(4, 4, 1, 0) end)
assert(effects:Remaining(4) == 4 and effects:Remove(4) and not effects:Remove(4))

local grid = Simulation.Targets(10)
grid:Set(5, -1, 0)
grid:Set(3, 1, 0)
grid:Set(9, 0, 2)
assert(grid:Nearest(0, 0, 1, -1) == 3 and Simulation.TargetCount(grid, 0, 0, 1) == 2)
grid:Set(3, 18, 4)
grid:Set(3, 19, 4)
assert(grid:Nearest(0, 0, 1, -1) == 5 and grid:Nearest(19, 4, 0, -1) == 3)
assert(grid:Remove(5) and not grid:Remove(5))
assert(grid:Nearest(0, 0, 1, -1) == -1 and Simulation.TargetCount(grid, 0, 0, 10000) == 2)

-- Independent BFS checks every arrangement of obstacles on a 3 by 3 board.
local board = Simulation.Board(3, 3)
assert(board:Cell(-1, 1) == -1 and board:Cell(2, 2) == 8)
assert(board:X(5) == 2 and board:Y(5) == 1)
assert(Simulation.PathLength(board, 3, 3) == 1 and Simulation.PathLength(board, 0, 9) == 0)
local function bfs(mask)
    if mask & 1 ~= 0 then return 0 end
    local queue, lengths = {0}, {[0] = 1}
    for _, cell in ipairs(queue) do
        if cell == 8 then return lengths[cell] end
        for _, nextCell in ipairs({cell - 3, cell + 3, cell - 1, cell + 1}) do
            if nextCell >= 0 and nextCell <= 8 and math.abs(nextCell % 3 - cell % 3) <= 1
                and (mask & (1 << nextCell)) == 0 and not lengths[nextCell] then
                lengths[nextCell] = lengths[cell] + 1
                table.insert(queue, nextCell)
            end
        end
    end
    return 0
end
for mask = 0, 511 do
    for i = 0, 8 do board:SetBlocked(i, mask & (1 << i) ~= 0) end
    assert(Simulation.PathLength(board, 0, 8) == bfs(mask), "path mismatch " .. mask)
end
local detour = Simulation.Board(5, 4)
for y = 0, 2 do detour:SetBlocked(detour:Cell(2, y), true) end
assert(Simulation.PathLength(detour, 0, 4) == 11)
print("Portable gameplay modules passed, including 512 A* comparisons.")
