using HotPotato.Syntax.Ast;
using NUnit.Framework;

namespace HotPotato.Syntax.Tests;

public sealed class MutationStatementTests
{
    [TestCase("i++;")]
    [TestCase("++i;")]
    [TestCase("i--;")]
    [TestCase("--i;")]
    [TestCase("values[i] += 1;")]
    [TestCase("_ = F();")]
    [TestCase("for (i = 0; i < 10; i++) { }")]
    [TestCase("for (var i = 0; i < 10; ++i) { }")]
    public void AllowsStandaloneMutation(string statement)
    {
        var result = new HotPotatoParserService().Parse($"void F() {{ {statement} }}");
        Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
        Assert.That(AstBuilder.Build(result), Is.Not.Null);
    }

    [TestCase("var y = (x = 10);")]
    [TestCase("var y = x++;")]
    [TestCase("var y = ++x;")]
    [TestCase("Send(x += 3);")]
    [TestCase("x = y = 10;")]
    [TestCase("return ++x;")]
    [TestCase("if (x = 1) { }")]
    [TestCase("var callback = (n) => n++;")]
    [TestCase("x++ + 2;")]
    [TestCase("for (; i++ < 10;) { }")]
    public void RejectsMutationUsedAsValue(string statement) =>
        Assert.That(new HotPotatoParserService().Parse($"void F() {{ {statement} }}").Succeeded, Is.False);
}
