using HotPotato.Compiler.Ir;
using HotPotato.Compiler.Types;
using NUnit.Framework;

namespace HotPotato.Compiler.Tests;

public sealed class CompilerTests
{
	[Test]
	public void LowersActualFibonacciExampleAndComputesItsGlobalConstant()
	{
		var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "Examples", "basics", "Fibonacci.hp");
		var result = new CompilerService().Compile(File.ReadAllText(path), path);
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		Assert.That(result.Succeeded, Is.True);

		var program = result.Program!;
		var function = program.Functions.Single();
		Assert.That(function.Name, Is.EqualTo("Fibonacci"));
		Assert.That(function.ReturnLayout, Is.EqualTo((PrimitiveType[])[PrimitiveType.U64]));
		Assert.That(function.Parameters.Single().Type, Is.EqualTo(PrimitiveType.U32));
		Assert.That(function.Blocks.Count, Is.GreaterThanOrEqualTo(5));
		Assert.That(function.Blocks.Any(block => block.Terminator is IrTerminator.Branch), Is.True);
		Assert.That(function.Blocks.Any(block => block.Terminator is IrTerminator.Jump jump && jump.Target < block.Id),
			Is.True);
		Assert.That(program.Globals.Single(), Is.EqualTo(new IrGlobal("TenthFibonacci", PrimitiveType.U64, 55)));
	}

	[Test]
	public void ResolvesFunctionAndConstantDeclarationsBeforeTheirBodies()
	{
		var result =
			new CompilerService().Compile(
				"const u64 Answer = Get(); u64 Get() { return Base + 2; } const u64 Base = 40;");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		Assert.That(result.Program!.Globals.Single(global => global.Name == "Answer").Bits, Is.EqualTo(42UL));
	}

	[Test]
	public void ReportsUnsupportedTypeWithoutDevelopmentPhase()
	{
		var result = new CompilerService().Compile("char F() { return 'x'; }");
		Assert.That(result.Diagnostics.Single().Code, Is.EqualTo("HP2001"));
		Assert.That(result.Diagnostics.Single().Message, Is.EqualTo("Type 'char' is not implemented yet."));
	}

	[TestCase("i32 F() { return unknown; }", "HP2004")]
	[TestCase("u8 F() { return <u32>1; }", "HP2002")]
	[TestCase("u8 F() { return <u8>255 + <u8>1; }", "HP2010")]
	[TestCase("i32 F(i32 x) { return x / 0; }", "HP2010")]
	[TestCase("i32 F() { var x = 1; return 2; }", "HP2007")]
	[TestCase("i32 F() { if (true) { return 1; } }", "HP2006")]
	[TestCase("i32 F() { F(); return 1; }", "HP2008")]
	[TestCase("void F(i32 x) { x; }", "HP2008")]
	[TestCase("void F() { 1 + 2; }", "HP2008")]
	[TestCase("void F() { _ = Description; }", "HP2004")]
	[TestCase("i32 F() { const i32 x = 1; x = 2; return x; }", "HP2009")]
	[TestCase("const i32 A = B; const i32 B = A;", "HP2011")]
	public void RejectsInvalidProgramBeforeEmission(string source, string code)
	{
		var result = new CompilerService().Compile(source);
		Assert.That(result.Succeeded, Is.False);
		Assert.That(result.Program, Is.Null);
		Assert.That(result.Diagnostics.Select(d => d.Code),
			Does.Contain(code),
			string.Join(Environment.NewLine, result.Diagnostics));
	}

	[Test]
	public void RejectsTransitiveMutationInReadOnlyComponentMethods()
	{
		var result = new CompilerService().Compile("""
			import Core.Components;
			class Counter : StatefulComponent<CounterState> {}
			class CounterState : ComponentState<Counter, void> {
				protected override List<ComponentDescription> DescribeChildren() { return []; }
				i32 count;
				void Change() { count++; }
				[ReadOnly] void Invalid() { Change(); }
			}
			""");
		Assert.That(result.Diagnostics.Single().Code, Is.EqualTo("HP2012"));
	}

	[Test]
	public void RejectsStateOnStatelessComponentsAndExternalInstanceCalls()
	{
		var stateless = new CompilerService().Compile(
			"import Core.Components; class Bad : StatelessComponent { i32 count; " +
			"protected override List<ComponentDescription> DescribeChildren() { return []; } }");
		Assert.That(stateless.Diagnostics.Single().Code, Is.EqualTo("HP2002"));
		var external =
			new CompilerService().Compile(
				"import Core.Components; class Test : StatefulComponent<TestState> {} " +
				"class TestState : ComponentState<Test, void> { " +
				"protected override List<ComponentDescription> DescribeChildren() { return []; } " +
				"i32 Read() { return 1; } } i32 Answer() { return Test.Read(); }");
		Assert.That(external.Diagnostics.Single().Code, Is.EqualTo("HP2004"));
	}

	[Test]
	public void ComponentFingerprintDependsOnRelevantCodeAndConstantsRatherThanSourceOffsets()
	{
		const string source = """
			import Core.Components;
			const i32 Step = 2;
			i32 Twice(i32 value) { return value * 2; }
			class Clock : StatefulComponent<ClockState> {}
			class ClockState : ComponentState<Clock, void> {
				protected override List<ComponentDescription> DescribeChildren() { return []; }
				i32 count;
				i32 Tick() { count = Twice(count) + Step; return count; }
			}
			""";

		byte[] Fingerprint(string text)
		{
			var result = new CompilerService().Compile(text);
			Assert.That(result.Diagnostics, Is.Empty);

			return result.Program!.Components.Single().CodeIdentity;
		}

		var original = Fingerprint(source);
		Assert.That(Fingerprint(source.Replace("const i32 Step", "const i32 Unrelated = 123;\nconst i32 Step")),
			Is.EqualTo(original));
		Assert.That(Fingerprint("// comment\n" + source), Is.EqualTo(original));
		Assert.That(Fingerprint(source.Replace("Step = 2", "Step = 3")), Is.Not.EqualTo(original));
		Assert.That(Fingerprint(source.Replace("value * 2", "value * 3")), Is.Not.EqualTo(original));
	}

	[Test]
	public void ComponentLayoutIdentityIgnoresBehaviorAndInitialValuesButNotFieldIdentity()
	{
		const string source = """
			import Core.Components;
			class Clock : StatefulComponent<ClockState> { public i32 Offset { get; init; } }
			class ClockState : ComponentState<Clock, void> {
			    i32 count = 1;
			    i32 Tick() { return count + 1; }
			}
			""";

		byte[] Fingerprint(string text)
		{
			var result = new CompilerService().Compile(text);
			Assert.That(result.Diagnostics, Is.Empty);

			return result.Program!.Components.Single().LayoutIdentity!;
		}

		var original = Fingerprint(source);
		Assert.That(Fingerprint(source.Replace("count + 1", "count + 2")), Is.EqualTo(original));
		Assert.That(Fingerprint(source.Replace("count = 1", "count = 2")), Is.EqualTo(original));
		Assert.That(Fingerprint(source.Replace("count", "ticks")), Is.Not.EqualTo(original));
		Assert.That(Fingerprint(source.Replace("Offset", "Period")), Is.Not.EqualTo(original));
		Assert.That(Fingerprint(source.Replace("ClockState", "AnotherState")), Is.Not.EqualTo(original));
	}
}
