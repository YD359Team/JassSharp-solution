local player, button, owner, other = {name = "User"}, {}, {level = 7}, {}
local active, fail, tick, pauses = {}, nil, nil, 0
FRAMEEVENT_CONTROL_CLICK, FRAMEEVENT_SLIDER_VALUE_CHANGED, FRAMEEVENT_EDITBOX_TEXT_CHANGED = 1, 2, 3
FRAMEEVENT_CHECKBOX_CHECKED, FRAMEEVENT_CHECKBOX_UNCHECKED = 4, 5
EVENT_UNIT_DAMAGED, EVENT_UNIT_DEATH, EVENT_UNIT_HERO_LEVEL = 6, 7, 8
EVENT_UNIT_SPELL_CAST, EVENT_UNIT_SPELL_EFFECT = 9, 10

function CreateTrigger()
    if fail == "create" then return nil end
    local t = {}
    active[t] = true
    return t
end
local function register(t, handle, kind)
    assert(active[t] and handle and kind and not t.kind)
    if fail == kind then return nil end
    t.kind, t.handle = kind, handle
    return {}
end
function TriggerRegisterUnitEvent(t, u, kind)
    assert(u == owner and kind >= EVENT_UNIT_DAMAGED)
    return register(t, u, kind)
end
function BlzTriggerRegisterFrameEvent(t, f, kind)
    assert(kind <= FRAMEEVENT_CHECKBOX_UNCHECKED)
    return register(t, f, kind)
end
function TriggerAddAction(t, handler)
    assert(active[t] and t.kind and handler and not t.action)
    if fail == "action" then return nil end
    t.action = handler
    return handler
end
function TriggerRemoveAction(t, handler)
    assert(active[t] and handler and t.action == handler)
    t.action = nil
end
function DestroyTrigger(t)
    assert(active[t] and not t.action)
    active[t] = nil
end
local function action(handle, kind)
    local handler
    for t in pairs(active) do
        if t.handle == handle and t.kind == kind then
            assert(not handler, "duplicate trigger")
            handler = t.action
        end
    end
    return assert(handler, "missing trigger action")
end
function GetTriggerPlayer() return player end
function GetPlayerName(p) return p.name end
function BlzFrameSetText(f, text) f.text = text end
function BlzGetTriggerFrameValue() return 2.75 end
function BlzGetTriggerFrameText() return "Hello" end
function GetEventDamageSource() return other end
function GetEventDamage() return 12.5 end
function GetKillingUnit() return other end
function GetHeroLevel(u) return u.level end
function GetSpellAbilityId() return 123 end
function GetSpellTargetUnit() return nil end
function CreateTimer() return {} end
function TimerStart(t, interval, periodic, handler)
    assert(interval == 1 and periodic)
    tick = handler
end
function PauseTimer(t) pauses = pauses + 1 end
function DestroyTimer(t) t.destroyed = true end

dofile(assert(arg[1]))
fail = "create"
local wrapper = FrameEventsDemo.Bind(button)
fail = nil
wrapper:ListenForClicks()
wrapper:ListenForClicks()
action(button, FRAMEEVENT_CONTROL_CLICK)()
assert(button.text == "User")
wrapper:Dispose()
wrapper:Dispose()
assert(not next(active))

local function checkFrame(bind, cases)
    local handle, received, frame = {}, {}
    frame = bind(handle, function(sender, who, value)
        assert(sender == frame and who == player)
        received[#received + 1] = value
    end)
    assert(not next(active), "partial subscription leaked")
    fail = nil
    assert(frame:ListenForChanges() and frame:ListenForChanges())
    local last
    for i, test in ipairs(cases) do
        last = action(handle, test[1])
        last()
        assert(received[i] == test[2])
    end
    frame:Dispose()
    frame:Dispose()
    last()
    assert(#received == #cases and not next(active) and not frame:ListenForChanges())
end
fail = FRAMEEVENT_CHECKBOX_UNCHECKED
checkFrame(FrameEventsDemo.BindCheckbox, {{FRAMEEVENT_CHECKBOX_CHECKED, true}, {FRAMEEVENT_CHECKBOX_UNCHECKED, false}})
fail = "action"
checkFrame(FrameEventsDemo.BindSlider, {{FRAMEEVENT_SLIDER_VALUE_CHANGED, 2.75}})
fail = "create"
checkFrame(FrameEventsDemo.BindEditor, {{FRAMEEVENT_EDITBOX_TEXT_CHANGED, "Hello"}})

local hero, seen = nil, {}
local function verify(name, ...)
    local expected = table.pack(...)
    return function(sender, ...)
        assert(hero == sender and sender:Handle() == owner and not seen[name])
        assert(select("#", ...) == expected.n)
        for i = 1, expected.n do assert(select(i, ...) == expected[i]) end
        seen[name] = true
    end
end
fail = "action"
hero = FrameEventsDemo.WatchHero(owner, verify("damage", other, 12.5))
assert(not next(active))
fail = EVENT_UNIT_DEATH
assert(not hero:ListenForDeath() and not next(active))
fail = nil
hero.Died:add(verify("death", other))
hero.LevelChanged:add(verify("level", 7))
hero.AbilityCast:add(verify("cast", 123, nil))
hero.AbilityEffect:add(verify("effect", 123, nil))
for i = 1, 2 do
    assert(hero:ListenForDamage() and hero:ListenForDeath() and hero:ListenForLevelChanges())
    assert(hero:ListenForCasts() and hero:ListenForEffects())
end
local damage = action(owner, EVENT_UNIT_DAMAGED)
damage()
action(owner, EVENT_UNIT_HERO_LEVEL)()
action(owner, EVENT_UNIT_SPELL_CAST)()
assert(seen.cast and not seen.effect)
action(owner, EVENT_UNIT_SPELL_EFFECT)()
action(owner, EVENT_UNIT_DEATH)()
assert(seen.damage and seen.level and seen.effect and seen.death)
hero:Dispose()
hero:Dispose()
damage()
assert(not next(active) and not hero:ListenForDamage() and hero:Handle() == nil)
assert(FrameEventsDemo.WatchHero(nil, nil):IsDisposed() and not next(active))

local clock = FrameEventsDemo.Start()
tick()
assert(pauses == 1)
clock:Dispose()
tick()
assert(pauses == 1)
print("Warcraft unit, frame and timer event adapters passed with stub natives.")
