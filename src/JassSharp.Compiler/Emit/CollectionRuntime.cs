namespace JassSharp.Emit;

// One instance per generated Lua chunk. Definitions must precede callers so that
// closures capture the same local functions and null sentinel across namespaces.
internal sealed class CollectionRuntime
{
    private readonly HashSet<string> _defined = new(StringComparer.Ordinal);
    private readonly List<string> _pending = [];

    public string Require(string name)
    {
        if (!_defined.Add(name)) return name;
        switch (name)
        {
            case "__collection_null":
                _pending.Add("""
                    local __collection_null = {}
                    """);
                break;
            case "__collection_store":
                Require("__collection_null");
                _pending.Add("""
                    local function __collection_store(value)
                        if value == nil then return __collection_null end
                        return value
                    end
                    """);
                break;
            case "__collection_load":
                Require("__collection_null");
                _pending.Add("""
                    local function __collection_load(value)
                        if value == __collection_null then return nil end
                        return value
                    end
                    """);
                break;
            case "__collection_from_end":
                _pending.Add("""
                    local function __collection_from_end(items, offset)
                        return items[#items - offset + 1]
                    end
                    """);
                break;
            case "__list_remove":
                Require("__collection_store");
                _pending.Add("""
                    local function __list_remove(t, v)
                        v = __collection_store(v)
                        for i = 1, #t do
                            if t[i] == v then
                                table.remove(t, i)
                                return true
                            end
                        end
                        return false
                    end
                    """);
                break;
            case "__list_indexof":
                Require("__collection_store");
                _pending.Add("""
                    local function __list_indexof(t, v)
                        v = __collection_store(v)
                        for i = 1, #t do
                            if t[i] == v then return i - 1 end
                        end
                        return -1
                    end
                    """);
                break;
            case "__queue_new":
                _pending.Add("""
                    local function __queue_new()
                        return { _items = {}, _first = 1, _last = 0 }
                    end
                    """);
                break;
            case "__queue_count":
                _pending.Add("""
                    local function __queue_count(q)
                        return q._last - q._first + 1
                    end
                    """);
                break;
            case "__queue_enqueue":
                Require("__collection_store");
                _pending.Add("""
                    local function __queue_enqueue(q, value)
                        q._last = q._last + 1
                        q._items[q._last] = __collection_store(value)
                    end
                    """);
                break;
            case "__queue_dequeue":
                Require("__queue_count");
                Require("__collection_load");
                _pending.Add("""
                    local function __queue_dequeue(q)
                        if __queue_count(q) <= 0 then error("Queue is empty") end
                        local value = __collection_load(q._items[q._first])
                        q._items[q._first] = nil
                        q._first = q._first + 1
                        if q._first > q._last then q._first = 1; q._last = 0 end
                        return value
                    end
                    """);
                break;
            case "__queue_peek":
                Require("__queue_count");
                Require("__collection_load");
                _pending.Add("""
                    local function __queue_peek(q)
                        if __queue_count(q) <= 0 then error("Queue is empty") end
                        return __collection_load(q._items[q._first])
                    end
                    """);
                break;
            case "__stack_new":
                _pending.Add("""
                    local function __stack_new()
                        return { _items = {} }
                    end
                    """);
                break;
            case "__stack_push":
                Require("__collection_store");
                _pending.Add("""
                    local function __stack_push(s, value)
                        table.insert(s._items, __collection_store(value))
                    end
                    """);
                break;
            case "__stack_pop":
                Require("__collection_load");
                _pending.Add("""
                    local function __stack_pop(s)
                        if #s._items == 0 then error("Stack is empty") end
                        return __collection_load(table.remove(s._items))
                    end
                    """);
                break;
            case "__stack_peek":
                Require("__collection_load");
                _pending.Add("""
                    local function __stack_peek(s)
                        if #s._items == 0 then error("Stack is empty") end
                        return __collection_load(s._items[#s._items])
                    end
                    """);
                break;
            case "__dictionary_new":
                _pending.Add("""
                    local function __dictionary_new()
                        local items = {}
                        setmetatable(items, {
                            __index = function(_, key)
                                error("The given key was not present in the dictionary: " .. tostring(key))
                            end
                        })
                        return { _items = items, _count = 0 }
                    end
                    """);
                break;
            case "__dictionary_add":
                Require("__collection_store");
                _pending.Add("""
                    local function __dictionary_add(d, key, value)
                        if key == nil then error("Dictionary key cannot be nil") end
                        if value == nil then error("Dictionary value cannot be nil") end
                        if rawget(d._items, key) ~= nil then error("An item with the same key already exists") end
                        d._items[key] = __collection_store(value)
                        d._count = d._count + 1
                    end
                    """);
                break;
            case "__dictionary_remove":
                _pending.Add("""
                    local function __dictionary_remove(d, key)
                        if rawget(d._items, key) == nil then return false end
                        d._items[key] = nil
                        d._count = d._count - 1
                        return true
                    end
                    """);
                break;
            case "__dictionary_tryadd":
                Require("__collection_store");
                _pending.Add("""
                    local function __dictionary_tryadd(d, key, value)
                        if key == nil or rawget(d._items, key) ~= nil then return false end
                        d._items[key] = __collection_store(value)
                        d._count = d._count + 1
                        return true
                    end
                    """);
                break;
            case "__dictionary_tryremove":
                Require("__dictionary_remove");
                _pending.Add("""
                    local function __dictionary_tryremove(d, key)
                        return __dictionary_remove(d, key)
                    end
                    """);
                break;
            case "__dictionary_set":
                Require("__collection_store");
                _pending.Add("""
                    local function __dictionary_set(d, key, value)
                        if key == nil then error("Dictionary key cannot be nil") end
                        if rawget(d._items, key) == nil then d._count = d._count + 1 end
                        d._items[key] = __collection_store(value)
                    end
                    """);
                break;
            case "__dictionary_containskey":
                _pending.Add("""
                    local function __dictionary_containskey(d, key)
                        return rawget(d._items, key) ~= nil
                    end
                    """);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(name), name, "Unknown collection helper");
        }
        return name;
    }

    public void PrependTo(List<string> lines)
    {
        lines.InsertRange(0, _pending);
        _pending.Clear();
    }
}
