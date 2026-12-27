using HotPotato.Syntax.Ast;
using NUnit.Framework;

namespace HotPotato.Syntax.Tests;

public sealed class ShiftTests
{
    [TestCase("value >> 4", ">>")]
    [TestCase("value << 3", "<<")]
    [TestCase("value>><u8>2", ">>")]
    [TestCase("value<<<u8>2", "<<")]
    [TestCase("Read<Box<u8>>(buffer) >> 4", ">>")]
    public void ParsesShiftAndTypedOperands(string expression, string op)
    {
        var result = ParseReturn(expression);
        Assert.That(result.Kind, Is.EqualTo("binary"));
        Assert.That(result.Value, Is.EqualTo(op));
    }

    [Test]
    public void ShiftPrecedenceIsBetweenAdditionAndComparison()
    {
        var result = ParseReturn("a + b << c + d > e");
        Assert.That(result.Value, Is.EqualTo(">"));
        var shift = result.Children[0];
        Assert.That(shift.Value, Is.EqualTo("<<"));
        Assert.That(shift.Children.Select(node => node.Value), Is.EqualTo(new[] { "+", "+" }));
    }

    [TestCase("value > > 4")]
    [TestCase("value < < 4")]
    [TestCase("value >/* comment */> 4")]
    public void RejectsSeparatedShiftCharacters(string expression) =>
        Assert.That(new HotPotatoParserService().Parse($"u8 F() {{ return {expression}; }}").Succeeded, Is.False);

    [Test]
    public void AdjacentNestedTypeClosersAreNotAShift()
    {
        var result = new HotPotatoParserService().Parse("Box<Box<u8>> F(Box<Box<u8>> value) { return value; }");
        Assert.That(result.Diagnostics, Is.Empty);
        Assert.That(AstBuilder.Build(result), Is.Not.Null);
    }

    private static AstNode ParseReturn(string expression)
    {
        var result = new HotPotatoParserService().Parse($"u8 F() {{ return {expression}; }}");
        Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
        return AstBuilder.Build(result)!.Children.Single().Children.Single(node => node.Kind == "block").Children.Single().Children.Single();
    }
}
