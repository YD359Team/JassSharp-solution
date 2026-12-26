local path = arg[1] or "samples/structs/bin/Tiles.lua"
local host = setmetatable({}, { __index = _G })
assert(loadfile(path, "t", host))()

local a, b = host.Origin(), host.Origin()
assert(not rawequal(a, b) and host.Same(a, b))
local nextTile = host.Step(a)
assert(a.X == 0 and nextTile.X == 1 and host.Different(a, nextTile))
assert(a:IsAdjacent(nextTile) and not a:IsAdjacent(a:Offset(1, 1)))
assert(a:ManhattanDistance(a:Offset(-3, 5)) == 8)
assert(host.Locate() == 1)
assert(host.Inside(0, 0) and host.Inside(9, 9) and not host.Inside(10, 9))
assert(not host.TouchingEdges())
assert(host.Normalize(-5) == 0 and host.Normalize(8) == 8)

-- Confirm that the two local-only paths never construct a table via TileCoord.new.
local create = host.TileCoord.new
host.TileCoord.new = function() error("temporary TileCoord escaped scalar replacement") end
assert(host.SquaredDistance(3, 4) == 25)
local reads = 0
assert(host.SampleX(function() reads = reads + 1 return reads end) == 2)
assert(reads == 2, "read the first coordinate twice or dropped the unused coordinate")
host.TileCoord.new = create
print("Readonly structs, structural equality, tile bounds and scalar replacement passed.")
