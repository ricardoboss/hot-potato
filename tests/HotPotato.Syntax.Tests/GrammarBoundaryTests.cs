using HotPotato.Syntax.Ast;
using NUnit.Framework;

namespace HotPotato.Syntax.Tests;

public sealed class GrammarBoundaryTests
{
    [TestCase("<")]
    [TestCase(">")]
    [TestCase("<=")]
    [TestCase(">=")]
    public void TypedLiteralCanFollowComparisonOperator(string op)
    {
        var result = new HotPotatoParserService().Parse($"bool F(u8 x) {{ return x {op} <u8>10; }}");
        Assert.That(result.Succeeded, Is.True, string.Join(Environment.NewLine, result.Diagnostics));
        var comparison = Descendants(AstBuilder.Build(result)!).Single(node => node.Kind == "binary");
        Assert.That(comparison.Value, Is.EqualTo(op));
        Assert.That(comparison.Children[1].Kind, Is.EqualTo("literal"));
        Assert.That(comparison.Children[1].Children.Single().Value, Is.EqualTo("u8"));
    }

    [Test]
    public void NestedGenericsConsumeTheirOwnClosingBrackets()
    {
        var result = new HotPotatoParserService().Parse("Result<Result<u8, E>, E> F() { return Ok(Ok(<u8>1)); }");
        Assert.That(result.Succeeded, Is.True, string.Join(Environment.NewLine, result.Diagnostics));
        var ast = AstBuilder.Build(result)!;
        Assert.That(Descendants(ast).Count(node => node.Kind == "genericArguments"), Is.EqualTo(2));
    }

    [Test]
    public void GenericCallAcceptsConstAndTypeArguments()
    {
        var result = new HotPotatoParserService().Parse("u8 F() { return G<u8, 4>(<u8>1); }");
        Assert.That(result.Succeeded, Is.True, string.Join(Environment.NewLine, result.Diagnostics));
        var call = Descendants(AstBuilder.Build(result)!).Single(node => node.Kind == "call");
        Assert.That(call.Children.Single(node => node.Kind == "genericArguments").Children.Select(node => node.Value), Is.EqualTo(new[] { "u8", "4" }));
    }

    [TestCase("' '")]
    [TestCase("'é'")]
    [TestCase("'😀'")]
    public void DirectCharacterLiteralContainsOneScalar(string literal)
    {
        var result = new HotPotatoParserService().Parse($"char F() {{ return {literal}; }}");
        Assert.That(result.Succeeded, Is.True, string.Join(Environment.NewLine, result.Diagnostics));
    }

    [TestCase("''")]
    [TestCase("'ab'")]
    [TestCase("'👨‍👩‍👧‍👦'")]
    public void RejectsDirectCharacterLiteralWithZeroOrMultipleScalars(string literal)
    {
        var result = new HotPotatoParserService().Parse($"char F() {{ return {literal}; }}");
        Assert.That(result.Diagnostics.Single().Code, Is.EqualTo("HP1003"));
    }

    [TestCase("a<b>(c)")]
    [TestCase("a < b > (c)")]
    public void GenericCallInterpretationDoesNotDependOnWhitespace(string expression)
    {
        var result = new HotPotatoParserService().Parse($"i32 F() {{ return {expression}; }}");
        Assert.That(result.Succeeded, Is.True, string.Join(Environment.NewLine, result.Diagnostics));
        Assert.That(Descendants(AstBuilder.Build(result)!).Any(node => node.Kind == "call"), Is.True);
    }

    [Test]
    public void ParenthesesForceComparisonInterpretation()
    {
        var result = new HotPotatoParserService().Parse("bool F() { return (a < b) > (c); }");
        Assert.That(result.Succeeded, Is.True, string.Join(Environment.NewLine, result.Diagnostics));
        var comparison = Descendants(AstBuilder.Build(result)!).Single(node => node.Kind == "return").Children.Single();
        Assert.That(comparison.Value, Is.EqualTo(">"));
        Assert.That(comparison.Children[0].Value, Is.EqualTo("<"));
    }

    private static IEnumerable<AstNode> Descendants(AstNode node) =>
        new[] { node }.Concat(node.Children.SelectMany(Descendants));
}
