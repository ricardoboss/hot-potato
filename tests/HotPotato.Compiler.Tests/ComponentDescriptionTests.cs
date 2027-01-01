using HotPotato.Compiler.Ir;
using NUnit.Framework;

namespace HotPotato.Compiler.Tests;

public sealed class ComponentDescriptionTests
{
	[Test]
	public void BindsDescriptionToStateThroughGenericBase()
	{
		var result = new CompilerService().Compile("""
			import Core.Components;

			abstract class CommonState<T, E> : ComponentState<T, E> {
			    protected override List<ComponentDescription> DescribeChildren() { return []; }
			}

			class Clock : StatefulComponent<ClockState> {}
			class ClockState : CommonState<Clock, void> {
			    i32 ticks = 1;
			    [NonBlocking]
			    public i32 Ticks() { return ticks; }
			}

			[EntryPoint, NonBlocking]
			public ComponentDescription Start() { return new Clock(); }
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		Assert.That(result.Program!.Components.Single().Name, Is.EqualTo("Clock"));
		Assert.That(result.Program.Functions.Single(function => function.Name == "ClockState.DescribeChildren").ChildDescriptions,
			Is.True);
		Assert.That(result.Program.Functions.Single(function => function.Name == "ClockState.Initialize").Initializer!.Cases,
			Is.Empty);
		var description = result.Program.Functions.Single(function => function.EntryPoint).Blocks
			.SelectMany(block => block.Instructions).OfType<IrInstruction.DescribeComponent>().Single();
		Assert.That(description.Component, Is.EqualTo("Clock"));
	}

	[Test]
	public void RejectsMismatchedStateClass()
	{
		var result = new CompilerService().Compile("""
			import Core.Components;
			class First : StatefulComponent<State> {}
			class Second : StatelessComponent {
			    protected override List<ComponentDescription> DescribeChildren() { return []; }
			}
			class State : ComponentState<Second, void> {
			    protected override List<ComponentDescription> DescribeChildren() { return []; }
			}
			""");
		Assert.That(result.Diagnostics.Any(diagnostic => diagnostic.Message.Contains("must refer to description")),
			Is.True);
	}

	[Test]
	public void RejectsDirectAccessToInternalRebuildBinding()
	{
		var result = new CompilerService().Compile("""
			void Rebuild() { Core.Components.Internal.RequestRebuild(); }
			""");
		Assert.That(result.Diagnostics, Is.Not.Empty);
	}

	[Test]
	public void RejectsRebuildDuringPureChildDescription()
	{
		var result = new CompilerService().Compile("""
			import Core.Components;
			class Root : StatefulComponent<State> {}
			class State : ComponentState<Root, void> {
			    protected override List<ComponentDescription> DescribeChildren() {
			        RequestRebuild();
			        return [];
			    }
			}
			""");
		Assert.That(result.Diagnostics.Any(diagnostic => diagnostic.Message.Contains("Pure")), Is.True);
	}


	[TestCase("[Stateful] class Root {}")]
	[TestCase("[Stateless] class Root {}")]
	[TestCase("class Root : StatelessComponent { " +
	          "protected override List<ComponentDescription> DescribeChildren() { return []; } } " +
	          "ComponentDescription Start() { return new Component<Root>(); }")]
	public void RejectsSupersededComponentSyntax(string source)
	{
		var result = new CompilerService().Compile("import Core.Components; " + source);
		Assert.That(result.Succeeded, Is.False);
	}

	[Test]
	public void RejectsUserDeclaredLifecycleMarkers()
	{
		var result = new CompilerService().Compile("""
			import Core.Components;
			class Root : StatefulComponent<State> {}
			class State : ComponentState<Root, void> {
			    protected override List<ComponentDescription> DescribeChildren() { return []; }
			    [Initialize, NonBlocking]
			    Result<void, void> Prepare() { return Ok(); }
			}
			""");
		Assert.That(result.Diagnostics.Any(diagnostic => diagnostic.Message.Contains("Lifecycle contracts")), Is.True);
	}

}
