local trigger, action, tick
local player, button = { name = "User" }, {}
FRAMEEVENT_CONTROL_CLICK = 1
function CreateTrigger() assert(not trigger); trigger = {}; return trigger end
function BlzTriggerRegisterFrameEvent(t, f, kind)
    assert(t == trigger and f == button and kind == FRAMEEVENT_CONTROL_CLICK)
    return {}
end
function TriggerAddAction(t, handler) assert(t == trigger); action = handler; return handler end
function TriggerRemoveAction(t, handler) assert(t == trigger and handler == action); action = nil end
function DestroyTrigger(t) assert(t == trigger and not action); trigger = nil end
function GetTriggerPlayer() return player end
function GetPlayerName(p) return p.name end
function BlzFrameSetText(f, text) f.text = text end
function CreateTimer() return {} end
function TimerStart(t, interval, periodic, handler)
    assert(interval == 1 and periodic)
    tick = handler
end
local pauses = 0
function PauseTimer(t) pauses = pauses + 1 end
function DestroyTimer(t) t.destroyed = true end

dofile(assert(arg[1]))
local wrapper = FrameEventsDemo.Bind(button)
wrapper:ListenForClicks()
action()
assert(button.text == "User")
wrapper:Dispose()
wrapper:Dispose()
assert(not trigger and not action)
local clock = FrameEventsDemo.Start()
tick()
assert(pauses == 1)
clock:Dispose()
tick()
assert(pauses == 1)
print("Warcraft button and timer event adapters passed with stub natives.")
