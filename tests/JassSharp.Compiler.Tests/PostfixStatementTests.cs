using JassSharp.Syntax;
using Xunit;

namespace JassSharp.Compiler.Tests;

public class PostfixStatementTests
{
    [Theory]
    [InlineData("++", "+")]
    [InlineData("--", "-")]
    public void ConsumesStatementTerminatorButLeavesForClosingParenthesis(string token, string op)
    {
        string source = $$"""
            namespace Steps
            {
                void Run()
                {
                    int i = 0;
                    i{{token}};
                    for (int j = 0; j < 5; j{{token}}) { i{{token}}; }
                    return;
                }
            }
            """;
        var body = new Parser(new Lexer(source).Lex()).ParseNamespace().Functions.Single().Body;
        Assert.Equal(4, body.Count);
        var loop = Assert.IsType<ForStmt>(body[2]);
        foreach (var statement in new[] { body[1], loop.Step, loop.Body.Single() })
        {
            var assign = Assert.IsType<AssignStmt>(statement);
            Assert.Equal(op, Assert.IsType<BinaryExpr>(assign.Value).Op);
        }
        Assert.IsType<ReturnStmt>(body[3]);
    }
}
