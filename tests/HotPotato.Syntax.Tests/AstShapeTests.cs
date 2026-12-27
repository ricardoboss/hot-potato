using HotPotato.Syntax.Ast;
using NUnit.Framework;

namespace HotPotato.Syntax.Tests;

public sealed class AstShapeTests
{
    [TestCase("for (;;) { }", false, false, false)]
    [TestCase("for (; i < 10;) { }", false, true, false)]
    [TestCase("for (i = 0;; i++) { }", true, false, true)]
    [TestCase("for (var i = 0; i < 10; i++) { }", true, true, true)]
    public void PreservesOmittedLoopClauses(string statement, bool initializer, bool condition, bool update)
    {
        var root = Body($"void F() {{ {statement} }}");
        var loop = root.Children.Single();
        Assert.That(loop.Kind, Is.EqualTo("for"));
        Assert.That(loop.Children.Select(node => node.Kind), Is.EqualTo(new[] { "forInitializer", "forCondition", "forUpdate", "block" }));
        Assert.That(loop.Children.Take(3).Select(node => node.Children.Count != 0), Is.EqualTo(new[] { initializer, condition, update }));
    }

    [TestCase("var")]
    [TestCase("i32")]
    public void ForeachRetainsItsElementType(string type)
    {
        var loop = Body($"void F() {{ foreach ({type} value in values) {{ }} }}").Children.Single();
        Assert.That(loop.Children[0].Kind, Is.EqualTo("type"));
        Assert.That(loop.Children[0].Value, Is.EqualTo(type));
    }

    [Test]
    public void BinaryChainHasProgressivelyGrowingSpans()
    {
        const string source = "i32 F() { return a + b + c; }";
        var value = Body(source).Children.Single().Children.Single();
        Assert.That(Slice(source, value), Is.EqualTo("a + b + c"));
        Assert.That(Slice(source, value.Children[0]), Is.EqualTo("a + b"));
    }

    [Test]
    public void PostfixChainHasProgressivelyGrowingSpans()
    {
        const string source = "i32 F() { return a.Get()[0].Value; }";
        var value = Body(source).Children.Single().Children.Single();
        Assert.That(Slice(source, value), Is.EqualTo("a.Get()[0].Value"));
        Assert.That(Slice(source, value.Children[0]), Is.EqualTo("a.Get()[0]"));
        Assert.That(Slice(source, value.Children[0].Children[0]), Is.EqualTo("a.Get()"));
        Assert.That(Slice(source, value.Children[0].Children[0].Children[0]), Is.EqualTo("a.Get"));
    }

    private static string Slice(string source, AstNode node) => source.Substring(node.Span.Start, node.Span.Length);

    private static AstNode Body(string source)
    {
        var result = new HotPotatoParserService().Parse(source);
        Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
        return AstBuilder.Build(result)!.Children.Single().Children.Single(node => node.Kind == "block");
    }
}
