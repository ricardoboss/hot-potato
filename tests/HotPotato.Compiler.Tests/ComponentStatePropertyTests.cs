using HotPotato.Compiler.Ir;
using NUnit.Framework;

namespace HotPotato.Compiler.Tests;

public sealed class ComponentStatePropertyTests
{
	[Test]
	public void BacksStatePropertiesWithFieldsAndExposesPublicGetters()
	{
		var result = new CompilerService().Compile("""
			import Core.Components;
			public class Root : StatefulComponent<RootState> { public u32 Count { get; init; } = 42; }
			class RootState : ComponentState<Root, void> {
				public u32 Count { get; private set; } = 5;
				public bool Ready { get; } = true;
				public u32 Secret { private get; set; } = 8;
				u32 Hidden { get; set; } = 3;

				[NonBlocking]
				public void Increment() { Count++; Secret = Count; Hidden = Secret; }

				[NonBlocking]
				public u32 ConfigurationCount() { return Description.Count; }
			}
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		var component = result.Program!.Components.Single();
		Assert.That(component.Configuration.Select(field => field.Name), Is.EqualTo(new[] { "Count" }));
		Assert.That(component.Methods, Does.Contain("RootState.Increment").And.Contain("RootState.ConfigurationCount"));
		Assert.That(component.Methods, Does.Not.Contain("Root.Increment"));
		Assert.That(component.Fields.Select(field => field.Name),
			Is.EqualTo(new[] { "Count", "Ready", "Secret", "Hidden" }));
		Assert.That(component.Fields.Select(field => field.InitialBits), Is.EqualTo(new ulong[] { 5, 1, 8, 3 }));
		Assert.That(component.DebugGetters.Select(getter => getter.Name),
			Is.EqualTo(new[] { "RootState.Count", "RootState.Ready" }));
		Assert.That(component.DebugGetters.All(getter => getter.DebugCallable && getter.NonBlocking), Is.True);
		Assert.That(component.DebugGetters.All(getter =>
			getter.Blocks.Single().Instructions.Single() is IrInstruction.LoadField), Is.True);
		Assert.That(result.Program.Functions.Any(function => function.Name == "RootState.Count"), Is.False);
	}

	[TestCase("public u32 Count { get; }", "Count = 1;", "read-only")]
	[TestCase("public u32 Count { get; }", "Count++;", "read-only")]
	[TestCase("public u32 Count { get; public set; }", "", "visibility more restrictive")]
	[TestCase("public u32 Count { private get; private set; }", "", "visibility more restrictive")]
	[TestCase("u32 Count { get; public set; }", "", "visibility more restrictive")]
	[TestCase("public u32 Count { get; get; }", "", "auto-properties")]
	[TestCase("public u32 Count { set; }", "", "auto-properties")]
	[TestCase("public u32 Count { get; init; }", "", "auto-properties")]
	[TestCase("public u32 Count { get { return 1; } set; }", "", "auto-properties")]
	public void RejectsInvalidStateAccess(string declaration, string body, string message)
	{
		var result = new CompilerService().Compile($$"""
			import Core.Components;
			class Root : StatefulComponent<RootState> {}
			class RootState : ComponentState<Root, void> {
				{{declaration}}
				[NonBlocking]
				public void Change() { {{body}} }
			}
			""");
		Assert.That(
			result.Diagnostics.Any(diagnostic => diagnostic.Message.Contains(message, StringComparison.Ordinal)),
			Is.True,
			string.Join(Environment.NewLine, result.Diagnostics));
	}
}
