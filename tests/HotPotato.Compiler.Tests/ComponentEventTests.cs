using HotPotato.Compiler.Types;
using NUnit.Framework;

namespace HotPotato.Compiler.Tests;

public sealed class ComponentEventTests
{
	[Test]
	public void EventDeclarationsCarryPayloadLayoutAndCoalescingOutsideConfiguration()
	{
		var result = new CompilerService().Compile("""
			import Core.Components;
			struct Sample { public u16 Value; public bool Alert; }
			class Sensor : StatelessComponent {
			    [Coalescing]
			    public event Sample Changed;
			    public event u32 Error;
			    public u64 Period { get; init; } = 1000;
			    protected override List<ComponentDescription> DescribeChildren() { return []; }
			}
			[EntryPoint, NonBlocking]
			public ComponentDescription Start() { return new Sensor(); }
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		var component = result.Program!.Components.Single();
		Assert.That(component.Configuration, Has.Count.EqualTo(1));
		Assert.That(component.Events, Has.Count.EqualTo(2));
		Assert.That(component.Events[0].Payload, Is.EqualTo(new[] { PrimitiveType.U16, PrimitiveType.Bool }));
		Assert.That(component.Events[0].Coalescing, Is.True);
		Assert.That(component.Events[1].Coalescing, Is.False);
	}

	[Test]
	public void RejectedValuePreservesPayloadAndError()
	{
		var result = new CompilerService().Compile("""
			import Core.Events;
			Rejected<u32, EventError> Failure(u32 value) {
			    return new Rejected<u32, EventError> { Error = EventError.QueueFull, Payload = value };
			}
			u32 Read() {
			    var rejected = Failure(42);
			    return rejected.Payload;
			}
			const u32 Answer = Read();
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		Assert.That(result.Program!.Globals.Single(global => global.Name == "Answer").Bits, Is.EqualTo(42UL));
	}
}
