using NUnit.Framework;

namespace HotPotato.Syntax.Tests;

public sealed class DiagnosticTests
{
    [Test]
    public void ReportsMultipleErrorsAndRecovers()
    {
        var result = new HotPotatoParserService().Parse("public i32 First() {\n    return 1\n}\npublic i32 Second() {\n    return 2\n}");
        Assert.That(result.Succeeded, Is.False);
        Assert.That(result.Diagnostics.Select(d => (d.Span.Line, d.Span.Column)), Is.EqualTo(new[] { (3, 1), (6, 1) }));
        Assert.That(result.Root.Children.Count(node => node.Kind == "topLevelDeclaration"), Is.EqualTo(2));
    }

    [Test]
    public void ReportsInvalidCharacter()
    {
        var result = new HotPotatoParserService().Parse("public i32 Example() { return @1; }");
        Assert.That(result.Diagnostics.Any(d => d.Code == "HP1001"), Is.True);
        Assert.That(result.Diagnostics.First(d => d.Code == "HP1001").Span.Column, Is.EqualTo(31));
    }

    [Test]
    public void RetainsCommentsAndSourceLocations()
    {
        var result = new HotPotatoParserService().Parse("// comment\npublic i32 Example() { return <i32>42; }");
        Assert.That(result.Succeeded, Is.True);
        Assert.That(result.Tokens.Single(t => t.Kind == "LineComment").IsTrivia, Is.True);
        var token = result.Tokens.Single(t => t.Text == "42");
        Assert.That(token.Span.Line, Is.EqualTo(2));
        Assert.That(result.Source.Text.Substring(token.Span.Start, token.Span.Length), Is.EqualTo("42"));
    }

    [TestCase("public i32 F() { return 42<i32>; }")]
    [TestCase("public i32 F() { return (x) => ; }")]
    [TestCase("public i32 F() { return <i32>; }")]
    public void RejectsMalformedSyntax(string text) =>
        Assert.That(new HotPotatoParserService().Parse(text).Succeeded, Is.False);
}
