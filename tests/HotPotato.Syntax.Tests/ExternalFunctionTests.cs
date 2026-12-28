using HotPotato.Syntax.Ast;
using NUnit.Framework;

namespace HotPotato.Syntax.Tests;

public sealed class ExternalFunctionTests
{
	[Test]
	public void ExternalFunctionRetainsModifierWithoutBody()
	{
		var result = new HotPotatoParserService().Parse("[NonBlocking] public external u64 Now();");
		Assert.That(result.Succeeded, Is.True, string.Join(Environment.NewLine, result.Diagnostics));
		var function = AstBuilder.Build(result)!.Children.Single();
		Assert.That(function.Kind, Is.EqualTo(AstKind.Function));
		Assert.That(function.Value, Is.EqualTo("Now"));
		Assert.That(function.Children.Any(child => child.Kind == AstKind.Modifier && child.Value == "external"),
			Is.True);
		Assert.That(function.Children.Any(child => child.Kind == AstKind.Block), Is.False);
	}

	[TestCase("u64 Now();")]
	[TestCase("external u64 Now() { return 0; }")]
	public void RejectsMismatchedBody(string source)
	{
		Assert.That(new HotPotatoParserService().Parse(source).Succeeded, Is.False);
	}
}
