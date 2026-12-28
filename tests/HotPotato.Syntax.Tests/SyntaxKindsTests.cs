using HotPotato.Grammar;
using NUnit.Framework;

namespace HotPotato.Syntax.Tests;

public sealed class SyntaxKindsTests
{
	[Test]
	public void GeneratedRuleKindsMatchAntlrRuleIndices()
	{
		var kinds = Enum.GetValues<SyntaxRuleKind>();
		Assert.That(kinds.Length, Is.EqualTo(HotPotatoParser.ruleNames.Length));

		foreach (var kind in kinds)
		{
			var name = HotPotatoParser.ruleNames[(int)kind];
			Assert.That(kind.ToString(), Is.EqualTo(char.ToUpperInvariant(name[0]) + name[1..]));
			Assert.That(kind.DisplayName(), Is.EqualTo(name));
		}
	}

	[Test]
	public void SyntaxNodesAndTokensExposeDisjointTypedIdentities()
	{
		var parsed = new HotPotatoParserService().Parse("i32 F() { return 1; }");
		Assert.That(parsed.Succeeded, Is.True);
		Assert.That(parsed.Root.RuleKind, Is.EqualTo(SyntaxRuleKind.CompilationUnit));
		Assert.That(parsed.Root.Token, Is.Null);

		var tokens = parsed.Tokens.Where(token => !token.IsTrivia).ToArray();
		Assert.That(tokens.Single(token => token.Text == "return").Kind, Is.EqualTo(SyntaxTokenKind.KeywordReturn));
		Assert.That(tokens.Single(token => token.Text == "F").Kind, Is.EqualTo(SyntaxTokenKind.Identifier));
		Assert.That(tokens.Single(token => token.Text == "1").Kind, Is.EqualTo(SyntaxTokenKind.Number));
		Assert.That(tokens[^1].Kind, Is.EqualTo(SyntaxTokenKind.Eof));
		Assert.That(tokens.Single(token => token.Text == "return").Kind.DisplayName(), Is.EqualTo("'return'"));

		foreach (var node in Descendants(parsed.Root))
			Assert.That(node.RuleKind.HasValue, Is.Not.EqualTo(node.Token is not null));
	}

	private static IEnumerable<SyntaxNode> Descendants(SyntaxNode node) =>
	[
		node, .. node.Children.SelectMany(Descendants)
	];
}
