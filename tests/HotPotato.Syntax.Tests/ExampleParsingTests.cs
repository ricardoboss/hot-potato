using HotPotato.Grammar;
using NUnit.Framework;
using HotPotato.Tests;
using HotPotato.Syntax.Ast;

namespace HotPotato.Syntax.Tests;

public sealed class ExampleParsingTests
{
	private static IEnumerable<TestCaseData> Examples() => ExampleFixtures.Cases(nameof(ParsesExample));

	[TestCaseSource(nameof(Examples))]
	public void ParsesExample(string path)
	{
		var result = new HotPotatoParserService().Parse(File.ReadAllText(path), path);
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		Assert.That(result.Root.RuleKind, Is.EqualTo(SyntaxRuleKind.CompilationUnit));
		Assert.That(result.Root.Children, Is.Not.Empty);
		Assert.That(AstBuilder.Build(result), Is.Not.Null);
	}
}
