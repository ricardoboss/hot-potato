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
			    public override List<ComponentDescription> DescribeChildren() { return []; }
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
		Assert.That(result.Program.Functions.Single(function => function.Name == "Clock.DescribeChildren").ChildDescriptions,
			Is.True);
		Assert.That(result.Program.Functions.Single(function => function.Name == "Clock.Initialize").Initializer!.Cases,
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
			    public override List<ComponentDescription> DescribeChildren() { return []; }
			}
			class State : ComponentState<Second, void> {
			    public override List<ComponentDescription> DescribeChildren() { return []; }
			}
			""");
		Assert.That(result.Diagnostics.Any(diagnostic => diagnostic.Message.Contains("must refer to description")),
			Is.True);
	}
}
