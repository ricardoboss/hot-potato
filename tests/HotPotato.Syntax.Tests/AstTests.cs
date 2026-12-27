using HotPotato.Syntax.Ast;
using NUnit.Framework;

namespace HotPotato.Syntax.Tests;

public sealed class AstTests
{
    [Test]
    public void FoldsBinaryPrecedenceWithoutGrammarScaffolding()
    {
        var ast = AstBuilder.Build(new HotPotatoParserService().Parse("i32 F() { return 1 + 2 * 3 - 4; }"));
        var result = Descendants(ast!).Single(node => node.Kind == "return").Children.Single();
        Assert.That(result.Kind, Is.EqualTo("binary"));
        Assert.That(result.Value, Is.EqualTo("-"));
        Assert.That(result.Children[0].Value, Is.EqualTo("+"));
        Assert.That(result.Children[0].Children[1].Value, Is.EqualTo("*"));
    }

    [Test]
    public void DistinguishesGroupedIdentifierFromNumericCast()
    {
        var ast = AstBuilder.Build(new HotPotatoParserService().Parse("i32 F(i32 x) { return (x) + (i32)<u8>2; }"));
        var value = Descendants(ast!).Single(node => node.Kind == "return").Children.Single();
        Assert.That(value.Kind, Is.EqualTo("binary"));
        Assert.That(value.Children[0].Kind, Is.EqualTo("identifier"));
        Assert.That(value.Children[1].Kind, Is.EqualTo("cast"));
        Assert.That(value.Children[1].Value, Is.EqualTo("i32"));
    }

    [Test]
    public void RefusesToLowerInvalidSyntax() =>
        Assert.That(AstBuilder.Build(new HotPotatoParserService().Parse("i32 F() { return ;")), Is.Null);

    private static IEnumerable<AstNode> Descendants(AstNode node) =>
        new[] { node }.Concat(node.Children.SelectMany(Descendants));
}
