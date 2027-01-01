using HotPotato.Syntax;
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
		Assert.That(indirect.MayBlock && !indirect.DebugCallable, Is.True);
		Assert.That(!answer.MayBlock && answer.DebugCallable, Is.True);
		Assert.That(result.Effects.Count(effect => effect.MayBlock && !effect.ExplicitMayBlock), Is.EqualTo(1));
	}

	[Test]
	public void ReportsProvableAnnotationsWithoutRemovingBoundaryContracts()
	{
		const string source = """
			[Pure, NoAlloc] u32 Calculate() { return 42; }
			[Pure] public u32 PublicApi() { return Calculate(); }
			[MayBlock] public void BlockingApi() {}
			[MayBlock] void InferredBlocking() { BlockingApi(); }
			[Pure, MayBlock, NoAlloc] void DeclaredBlocking() {}
			""";
		var service = new CompilerService();
		Assert.That(service.Compile(source).Diagnostics, Is.Empty);
		var result = service.Compile(source, reportEditorHints: true);
		Assert.That(result.Succeeded, Is.True);
		var spans = result.Diagnostics.Where(diagnostic => diagnostic.Code == EditorDiagnosticCodes.RedundantEffect)
			.Select(diagnostic => source.Substring(diagnostic.Span.Start, diagnostic.Span.Length)).ToArray();
		Assert.That(spans, Is.EquivalentTo(new[] { "[Pure, NoAlloc]", "[MayBlock]", "Pure, ", ", NoAlloc", }));
		Assert.That(result.Diagnostics.All(diagnostic => diagnostic.IsWarning), Is.True);
	}

	[Test]
	public void RetainsVirtualAndGenericEffectContracts()
	{
		var result = new CompilerService().Compile("""
			import Core.Components;
			abstract class Base : StatelessComponent {
			    [Pure] protected virtual i32 Read() { return 1; }
			}
			class Derived : Base {
			    [Pure] protected override i32 Read() { return 21; }
			}
			[Pure] T Choose<T>(T a) where T: copyable { return a; }
			public u32 Answer() { return Choose(<u32>42); }
			""", reportEditorHints: true);
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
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
			""", reportEditorHints: true);
		Assert.That(result.Diagnostics.Select(diagnostic => diagnostic.Code), Does.Contain("HP2012")
			.And.Not.Contain(EditorDiagnosticCodes.RedundantEffect));
	}
}
