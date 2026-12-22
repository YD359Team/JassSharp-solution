dofile(assert(arg[1]))
assert(SpawnTable.GuardianId() == 0x68303031, "expected h001")
assert(ObjectData == nil, "object initializers must not run in Lua")
