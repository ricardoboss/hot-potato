using HotPotato.Compiler.Ir;
using NUnit.Framework;

namespace HotPotato.Compiler.Tests;

public sealed class NamedArgumentTests
{
	[Test]
	public void BindsArgumentsByNameAndEvaluatesDefaults()
	{
		var result = new CompilerService().Compile("""
			const i32 Answer = Combine(c: 3, a: 2);
			i32 Combine(i32 first = 1, { i32 a, i32 b = Default(), i32 c }) {
				return first * 1000 + a * 100 + b * 10 + c;
			}
			i32 Default() { return 4; }
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		Assert.That(result.Program!.Globals.Single(global => global.Name == "Answer").Bits, Is.EqualTo(1243UL));
	}

	[Test]
	public void EvaluatesExplicitArgumentsInWrittenOrder()
	{
		var result = new CompilerService().Compile("""
			i32 First() { return 1; }
			i32 Second() { return 2; }
			i32 Third() { return 3; }
			i32 Combine(i32 a, { i32 b, i32 c }) { return a * 100 + b * 10 + c; }
			i32 Answer() { return Combine(First(), c: Second(), b: Third()); }
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		var calls = result.Program!.Functions.Single(function => function.Name == "Answer")
			.Blocks.SelectMany(block => block.Instructions)
			.OfType<IrInstruction.Call>()
			.ToList();
		string[] expectedNames = ["First", "Second", "Third", "Combine"];
		Assert.That(calls.Select(call => call.Function), Is.EqualTo(expectedNames));
		IrSlot[] expectedArguments = [calls[0].Targets.Single(), calls[2].Targets.Single(), calls[1].Targets.Single()];
		Assert.That(calls[^1].Arguments, Is.EqualTo(expectedArguments));
	}

	[TestCase("F(1, x: 2, x: 3)", "HP2005")]
	[TestCase("F(1, y: 2)", "HP2005")]
	[TestCase("F(1)", "HP2005")]
	[TestCase("F(1, 2)", "HP2005")]
	[TestCase("F(a: 1, x: 2)", "HP2005")]
	public void RejectsInvalidArgumentBinding(string call, string code)
	{
		var result = new CompilerService().Compile(
			$"i32 F(i32 a, {{ i32 x }}) {{ return a + x; }} i32 Answer() {{ return {call}; }}");
		Assert.That(result.Diagnostics.Select(diagnostic => diagnostic.Code), Does.Contain(code));
	}

	[Test]
	public void RejectsRequiredPositionalParameterAfterDefault()
	{
		var result = new CompilerService().Compile("i32 F(i32 a = 1, i32 b) { return a + b; }");
		Assert.That(result.Diagnostics.Select(diagnostic => diagnostic.Code), Does.Contain("HP2002"));
	}
}
