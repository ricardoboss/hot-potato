using HotPotato.Syntax.Ast;
using NUnit.Framework;

namespace HotPotato.Syntax.Tests;

public sealed class AstTests
{
	[Test]
	public void FoldsBinaryPrecedenceWithoutGrammarScaffolding()
	{
		var ast = AstBuilder.Build(new HotPotatoParserService().Parse("i32 F() { return 1 + 2 * 3 - 4; }"));
		var result = Descendants(ast!).Single(node => node.Kind == AstKind.Return).Children.Single();
		Assert.That(result.Kind, Is.EqualTo(AstKind.Binary));
		Assert.That(result.Value, Is.EqualTo("-"));
		Assert.That(result.Children[0].Value, Is.EqualTo("+"));
		Assert.That(result.Children[0].Children[1].Value, Is.EqualTo("*"));
	}

	[Test]
	public void DistinguishesGroupedIdentifierFromNumericCast()
	{
		var ast = AstBuilder.Build(new HotPotatoParserService().Parse("i32 F(i32 x) { return (x) + (i32)<u8>2; }"));
		var value = Descendants(ast!).Single(node => node.Kind == AstKind.Return).Children.Single();
		Assert.That(value.Kind, Is.EqualTo(AstKind.Binary));
		Assert.That(value.Children[0].Kind, Is.EqualTo(AstKind.Identifier));
		Assert.That(value.Children[1].Kind, Is.EqualTo(AstKind.Cast));
		Assert.That(value.Children[1].Value, Is.EqualTo("i32"));
	}

	[Test]
	public void RefusesToLowerInvalidSyntax() =>
		Assert.That(AstBuilder.Build(new HotPotatoParserService().Parse("i32 F() { return ;")), Is.Null);

	[Test]
	public void RecoversReceiverAndPreviousLocalsWithoutAcceptingIncompleteBuild()
	{
		var parsed = new HotPotatoParserService().Parse("void F() { var timer = 42; timer. }");
		Assert.That(parsed.Succeeded, Is.False);
		Assert.That(AstBuilder.Build(parsed), Is.Null);
		var recovered = AstBuilder.BuildRecovered(parsed);
		var nodes = Descendants(recovered).ToArray();
		Assert.That(nodes.Any(node => node is { Kind: AstKind.Variable, Value: "timer", }), Is.True);
		var receiver = AstBuilder.Build(new HotPotatoParserService().ParseExpression("timer"));
		Assert.That(receiver, Is.Not.Null);
		Assert.That(receiver!.Kind, Is.EqualTo(AstKind.Identifier));
		Assert.That(receiver.Value, Is.EqualTo("timer"));
	}

	private static IEnumerable<AstNode> Descendants(AstNode node) =>
		new[]
		{
			node,
		}.Concat(node.Children.SelectMany(Descendants));
}
