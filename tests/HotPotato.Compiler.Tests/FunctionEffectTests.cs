using NUnit.Framework;

namespace HotPotato.Compiler.Tests;

public sealed class FunctionEffectTests
{
	[Test]
	public void InfersBlockingThroughCallsAndRestrictsDebugInvocation()
	{
		var result = new CompilerService().Compile("""
			[MayBlock] void Wait() {}
			public void Indirect() { Wait(); }
			public u32 Answer() { return 42; }
			""", reportEditorHints: true);
		Assert.That(result.Diagnostics, Is.Empty);
		var indirect = result.Program!.Functions.Single(function => function.Name == "Indirect");
		var answer = result.Program.Functions.Single(function => function.Name == "Answer");
		Assert.That(indirect.NonBlocking || indirect.DebugCallable, Is.False);
		Assert.That(answer.NonBlocking && answer.DebugCallable, Is.True);
		Assert.That(result.Effects.Count(effect => effect.MayBlock && !effect.ExplicitMayBlock), Is.EqualTo(1));
	}

	[Test]
	public void RejectsTransitiveBlockingInAnEntryPoint()
	{
		var result = new CompilerService().Compile("""
			import Core.Components;
			class Root : StatelessComponent {}
			[MayBlock] void Wait() {}
			void Indirect() { Wait(); }
			[EntryPoint]
			ComponentDescription Start() {
				Indirect();
				return new Root();
			}
			""");
		Assert.That(result.Diagnostics.Select(diagnostic => diagnostic.Code), Does.Contain("HP2012"));
	}

	[TestCase("Pure")]
	[TestCase("ReadOnly")]
	[TestCase("NoAlloc")]
	public void RejectsTransitiveListEffectViolations(string effect)
	{
		var result = new CompilerService().Compile($$"""
			void Add(borrow mutable List<u32> values) { values.Add(1); }
			[{{effect}}]
			void Indirect(borrow mutable List<u32> values) { Add(values); }
			""");
		Assert.That(result.Diagnostics.Select(diagnostic => diagnostic.Code), Does.Contain("HP2012"));
	}
}
