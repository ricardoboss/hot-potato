using HotPotato.Compiler.Ir;
using NUnit.Framework;

namespace HotPotato.Compiler.Tests;

public sealed class EntryPointTests
{
	[Test]
	public void EntryPointReturnsTypedRootDescription()
	{
		var result = new CompilerService().Compile("""
		                                           import Core.Components;

		                                           [Stateful]
		                                           class Root {
		                                           	i32 count = 10;
		                                           }

		                                           [EntryPoint, NonBlocking]
		                                           public ComponentDescription Start() {
		                                           	return new Component<Root>();
		                                           }
		                                           """);
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		var entry = result.Program!.Functions.Single(function => function.EntryPoint);
		var description = entry.Blocks.SelectMany(block => block.Instructions)
			.OfType<IrInstruction.DescribeComponent>()
			.Single();
		Assert.That(description.Component, Is.EqualTo("Root"));
	}

	[TestCase("[EntryPoint] public ComponentDescription Start() { return new Component<Root>(); }")]
	[TestCase("[EntryPoint, NonBlocking] public i32 Start() { return 42; }")]
	[TestCase(
		"[EntryPoint, NonBlocking] public ComponentDescription Start(i32 value) { return new Component<Root>(); }")]
	[TestCase("[EntryPoint, NonBlocking] public ComponentDescription Start() { return new Component<Missing>(); }")]
	[TestCase("[EntryPoint, NonBlocking] public ComponentDescription Start() { return new Component<Root>(42); }")]
	public void RejectsInvalidEntryPoint(string declaration)
	{
		var result = new CompilerService().Compile("import Core.Components; [Stateful] class Root {} " + declaration);
		Assert.That(result.Succeeded, Is.False);
	}
}
