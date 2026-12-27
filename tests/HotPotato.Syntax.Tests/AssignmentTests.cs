using HotPotato.Syntax.Ast;
using NUnit.Framework;

namespace HotPotato.Syntax.Tests;

public sealed class AssignmentTests
{
    [TestCase("=")]
    [TestCase("+=")]
    [TestCase("-=")]
    [TestCase("*=")]
    [TestCase("/=")]
    [TestCase("%=")]
    [TestCase("&=")]
    [TestCase("|=")]
    [TestCase("^=")]
    [TestCase("<<=")]
    [TestCase(">>=")]
    public void RecognizesAssignmentOperator(string op)
    {
        var result = new HotPotatoParserService().Parse($"void F() {{ value {op} <u8>2; }}");
        Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
        var body = AstBuilder.Build(result)!.Children.Single().Children.Single(node => node.Kind == "block");
        var assignment = body.Children.Single().Children.Single();
        Assert.That(assignment.Kind, Is.EqualTo("assignment"));
        Assert.That(assignment.Value, Is.EqualTo(op));
        Assert.That(assignment.Children.Select(node => node.Value), Is.EqualTo(new[] { "value", "2" }));
    }

    [TestCase("< <=")]
    [TestCase("> >=")]
    [TestCase("& =")]
    [TestCase("| =")]
    [TestCase("^ =")]
    public void RejectsSeparatedCompoundAssignment(string op) =>
        Assert.That(new HotPotatoParserService().Parse($"void F() {{ value {op} 2; }}").Succeeded, Is.False);
}
