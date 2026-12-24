using JassSharp.Emit;
using JassSharp.Syntax;
using Xunit;

namespace JassSharp.Compiler.Tests;

public sealed class CollectionEmissionTests
{
    private static NsUnit Parse(string source) => new Parser(new Lexer(source).Lex()).ParseNamespace();

    [Fact]
    public void ArithmeticHasNoCollectionRuntime()
    {
        var lua = new LuaEmitter().Emit(Parse("namespace Plain { int Twice(int x) => x * 2; }"), headless: true);
        Assert.DoesNotContain("__collection_", lua);
        Assert.DoesNotContain("__queue_", lua);
        Assert.DoesNotContain("__stack_", lua);
        Assert.DoesNotContain("__dictionary_", lua);
        Assert.DoesNotContain("__list_", lua);
    }

    [Fact]
    public void ModulesInOneChunkShareTheNullSentinelAndOnlyPullRequiredHelpers()
    {
        var emitter = new LuaEmitter(sharedChunk: true);
        var first = emitter.Emit(Parse("namespace A { void Save(List<string> items) { items.Add(null); } }"), headless: true);
        var second = emitter.Emit(Parse("namespace B { string Load(List<string> items) { items.Add(null); return items[0]; } }"), headless: true);
        Assert.Contains("local function __collection_store", first);
        Assert.DoesNotContain("function __collection_load", first);
        Assert.Contains("local function __collection_load", second);
        Assert.DoesNotContain("function __collection_store", second);
        Assert.DoesNotContain("local __collection_null", second);
        Assert.DoesNotContain("__list_remove", first + second);
    }

    [Fact]
    public void DependenciesPrecedeUsersAndUnrelatedOperationsStayOut()
    {
        var lua = new LuaEmitter().Emit(Parse("namespace N { int Take(Queue<int> q) => q.Dequeue(); }"), headless: true);
        int count = lua.IndexOf("local function __queue_count", StringComparison.Ordinal);
        int take = lua.IndexOf("local function __queue_dequeue", StringComparison.Ordinal);
        Assert.True(count >= 0 && take > count && lua.IndexOf("function Take(", StringComparison.Ordinal) > take);
        Assert.DoesNotContain("__queue_enqueue", lua);
        Assert.DoesNotContain("__queue_new", lua);
        Assert.DoesNotContain("__stack_", lua);
    }
}
