using NUnit.Framework;

namespace HotPotato.Compiler.Tests;

public sealed class LogicalOperatorTests
{
	[TestCase("true && true", true)]
	[TestCase("true && false", false)]
	[TestCase("false && true", false)]
	[TestCase("false && false", false)]
	[TestCase("true || true", true)]
	[TestCase("true || false", true)]
	[TestCase("false || true", true)]
	[TestCase("false || false", false)]
	[TestCase("true || false && false", true)]
	[TestCase("(true || false) && false", false)]
	[TestCase("true && 5 == 5 && 3 < 4", true)]
	[TestCase("false && Risky(0)", false)]
	[TestCase("true || Risky(0)", true)]
	[TestCase("true && true && Risky(1)", true)]
	[TestCase("false || false || Risky(1)", true)]
	public void EvaluatesBooleanExpressionsAndShortCircuits(string expression, bool expected)
	{
		var source = $"bool Risky(i32 x) {{ return 1 / x == 1; }} const bool Answer = {expression};";
		var result = new CompilerService().Compile(source);
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		Assert.That(result.Program!.Globals.Single().Bits, Is.EqualTo(expected ? 1UL : 0UL));
	}

	[TestCase("1 && true")]
	[TestCase("false || 1")]
	public void RequiresBooleanOperands(string expression)
	{
		var result = new CompilerService().Compile($"bool Answer() {{ return {expression}; }}");
		Assert.That(result.Diagnostics.Select(diagnostic => diagnostic.Code), Does.Contain("HP2002"));
	}
}
