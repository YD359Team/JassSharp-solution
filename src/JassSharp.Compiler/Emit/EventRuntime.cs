namespace JassSharp.Emit;

internal static class EventRuntime
{
    // Weak keys keep a bound callback stable across modules without rooting its receiver.
    internal const string DelegateCache = """
        if not __jasssharp_bind then
            local receivers = setmetatable({}, { __mode = "k" })
            function __jasssharp_bind(receiver, name, bind)
                local methods = receivers[receiver]
                if not methods then
                    methods = {}
                    receivers[receiver] = methods
                end
                if not methods[name] then methods[name] = bind(receiver) end
                return methods[name]
            end
        end
        """;

    // Copy on subscription changes. Raising an event uses a stable snapshot without allocating.
    internal const string Events = """
        if not __jasssharp_event then
            local event = {}
            event.__index = event
            function event:add(handler)
                if handler == nil then return end
                local old, nextHandlers = self.handlers, {}
                for i = 1, #old do nextHandlers[i] = old[i] end
                nextHandlers[#old + 1] = handler
                self.handlers = nextHandlers
            end
            function event:remove(handler)
                local old = self.handlers
                for i = #old, 1, -1 do
                    if old[i] == handler then
                        local nextHandlers = {}
                        for j = 1, #old do
                            if j ~= i then nextHandlers[#nextHandlers + 1] = old[j] end
                        end
                        self.handlers = nextHandlers
                        return
                    end
                end
            end
            function event:__call(...)
                local handlers = self.handlers
                for i = 1, #handlers do handlers[i](...) end
            end
            function __jasssharp_event()
                return setmetatable({ handlers = {} }, event)
            end
        end
        """;
}
