using HotPotato.Syntax.Ast;
using NUnit.Framework;

namespace HotPotato.Syntax.Tests;

public sealed class InterpolationTests
{
    [Test]
    public void LowersTextAndVariableParts()
    {
        var source = "string F(string name) { return $\"Hello {name}! {{ok}}\"; }";
        var result = new HotPotatoParserService().Parse(source);
        Assert.That(result.Succeeded, Is.True, string.Join(Environment.NewLine, result.Diagnostics));
        var interpolation = Descendants(AstBuilder.Build(result)!).Single(node => node.Kind == "interpolatedString");
        Assert.That(interpolation.Children.Select(part => (part.Kind, part.Value)), Is.EqualTo(new[]
        {
            ("interpolationText", "Hello "),
            ("interpolationVariable", "name"),
            ("interpolationText", "! {{ok}}")
        }));
        var variable = interpolation.Children[1];
        Assert.That(source.Substring(variable.Span.Start, variable.Span.Length), Is.EqualTo("{name}"));
    }

    [TestCase("string F() { return $\"{ x }\"; }")]
    [TestCase("string F() { return $\"{{}}\"; }")]
    [TestCase("string F() { return $\"{x}{y}\"; }")]
    [TestCase("string F() { return $\"\\n{name}\"; }")]
    public void AcceptsVariableInterpolation(string source) =>
        Assert.That(new HotPotatoParserService().Parse(source).Diagnostics, Is.Empty);

    [TestCase("string F() { return $\"{x + 1}\"; }")]
    [TestCase("string F() { return $\"{x.Name}\"; }")]
    [TestCase("string F() { return $\"{x:00}\"; }")]
    [TestCase("string F() { return $\"{return}\"; }")]
    [TestCase("string F() { return $\"{}\"; }")]
    [TestCase("string F() { return $\"{x\"; }")]
    [TestCase("string F() { return $\"}\"; }")]
    public void RejectsUnsupportedOrMalformedInterpolation(string source) =>
        Assert.That(new HotPotatoParserService().Parse(source).Diagnostics.Single().Code, Is.EqualTo("HP1005"));

    [Test]
    public void ChecksOrdinaryEscapesInInterpolatedText() =>
        Assert.That(new HotPotatoParserService().Parse("string F() { return $\"\\q{name}\"; }").Diagnostics.Single().Code, Is.EqualTo("HP1004"));

    private static IEnumerable<AstNode> Descendants(AstNode node) =>
        new[] { node }.Concat(node.Children.SelectMany(Descendants));
}
