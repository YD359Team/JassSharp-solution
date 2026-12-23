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

    // Count is explicit so nil and false are ordinary values, including in the middle of a list.
    internal const string Observable = """
        if not __jasssharp_observable then
            local collection = {}
            collection.__index = collection
            local function checked(self, index, inserting)
                if index < 0 or index >= self.Count + (inserting and 1 or 0) or index % 1 ~= 0 then
                    error("ObservableCollection index out of range: " .. tostring(index), 3)
                end
                return index
            end
            local function notify(self, kind, index, oldIndex, oldItem, newItem)
                self.CollectionChanged({
                    Kind = kind, Index = index, OldIndex = oldIndex, OldItem = oldItem, NewItem = newItem
                })
            end
            function collection:get(index, reverse)
                return self.items[checked(self, reverse and self.Count - index or index)]
            end
            function collection:set(index, reverse, value)
                index = checked(self, reverse and self.Count - index or index)
                local old = self.items[index]
                self.items[index] = value
                notify(self, "Replace", index, index, old, value)
            end
            function collection:Insert(index, value)
                checked(self, index, true)
                for i = self.Count, index + 1, -1 do self.items[i] = self.items[i - 1] end
                self.items[index] = value
                self.Count = self.Count + 1
                notify(self, "Add", index, -1, nil, value)
            end
            function collection:Add(value)
                self:Insert(self.Count, value)
            end
            function collection:IndexOf(value)
                for i = 0, self.Count - 1 do
                    if self.items[i] == value then return i end
                end
                return -1
            end
            function collection:RemoveAt(index)
                local old = self:get(index)
                for i = index, self.Count - 2 do self.items[i] = self.items[i + 1] end
                self.Count = self.Count - 1
                self.items[self.Count] = nil
                notify(self, "Remove", index, index, old, nil)
            end
            function collection:Remove(value)
                local index = self:IndexOf(value)
                if index < 0 then return false end
                self:RemoveAt(index)
                return true
            end
            function collection:Move(from, to)
                local item = self:get(from)
                checked(self, to)
                if from == to then return end
                local step = from < to and 1 or -1
                for i = from, to - step, step do self.items[i] = self.items[i + step] end
                self.items[to] = item
                notify(self, "Move", to, from, item, item)
            end
            function collection:Clear()
                self.items, self.Count = {}, 0
                notify(self, "Reset", -1, -1, nil, nil)
            end
            function __jasssharp_observable()
                return setmetatable({ items = {}, Count = 0, CollectionChanged = __jasssharp_event() }, collection)
            end
        end
        """;
}
