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
	public void ChainedConnectionsPreserveWrittenRegistrationOrder()
	{
		var result = new CompilerService().Compile("""
			import Core.Components;
			import Core.Events;
			class Sensor : StatelessComponent { public event u32 Changed; }
			class Root : StatelessComponent {
			    [NonBlocking] void First(u32 value) {}
			    [NonBlocking] void Second(u32 value) {}
			    protected override List<ComponentDescription> DescribeChildren() {
			        return [new Sensor { Changed = Event<u32>.Connect(First, rank: 10).Connect(Second) }];
			    }
			}
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		IReadOnlyList<HotPotato.Compiler.Ir.IrInstruction.ConnectEvent> connections =
		[
			.. result.Program!.Functions.Single(function => function.ChildDescriptions)
				.Blocks.SelectMany(block => block.Instructions)
				.OfType<HotPotato.Compiler.Ir.IrInstruction.ConnectEvent>()
		];
		Assert.That(connections.Select(connection => connection.Handler),
			Is.EqualTo(new[] { "Root.First", "Root.Second" }));
		Assert.That(connections.Select(connection => connection.Event), Is.EqualTo(new[] { 0, 0 }));
	}

	[TestCase("Event<u32>.Connect(First).Connect(First, rank: 1)", "HP2003")]
	[TestCase("Event<u32>.Connect(First).Connect(Wrong)", "HP2002")]
	[TestCase("Event<u32>.Connect(First).Connect(Second, 1)", "HP2005")]
	[TestCase("Event<u32>.Connect(First).Other(Second)", "HP2002")]
	[TestCase("Event<void>.Connect(First).Connect(Second)", "HP2002")]
	public void RejectsInvalidConnectionChains(string initializer, string code)
	{
		var result = new CompilerService().Compile($$"""
			import Core.Components;
			import Core.Events;
			class Sensor : StatelessComponent { public event u32 Changed; }
			class Root : StatelessComponent {
			    [NonBlocking] void First(u32 value) {}
			    [NonBlocking] void Second(u32 value) {}
			    [NonBlocking] void Wrong() {}
			    protected override List<ComponentDescription> DescribeChildren() {
			        return [new Sensor { Changed = {{initializer}} }];
			    }
			}
			""");
		Assert.That(result.Diagnostics.Any(diagnostic => diagnostic.Code == code), Is.True,
			string.Join(Environment.NewLine, result.Diagnostics));
	}

	[Test]
	public void OwnedEventCallbacksHaveIndependentAccessAndOneConsumer()
	{
		var result = new CompilerService().Compile("""
			import Core.Components;
			import Core.Events;
			class Sensor : StatelessComponent { public event List<u8> Changed; }
			class Root : StatelessComponent {
			    [NonBlocking] void Read(borrow List<u8> value) {}
			    [NonBlocking] void Change(borrow mutable List<u8> value) { value.Add(7); }
			    [NonBlocking] void Consume(move List<u8> value) { _ = move value; }
			    protected override List<ComponentDescription> DescribeChildren() {
			        return [new Sensor {
			            Changed = Event<List<u8>>.Connect(Consume).Connect(Read).Connect(Change),
			        }];
			    }
			    [NonBlocking] void Recover(move Rejected<List<u8>, EventError> error) {
			        _ = move error.Payload;
			    }
			}
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		Assert.That(result.Program!.Functions.SelectMany(function => function.Blocks)
			.SelectMany(block => block.Instructions)
			.OfType<HotPotato.Compiler.Ir.IrInstruction.ConnectEvent>()
			.Select(connection => connection.Access), Is.EqualTo(new[]
			{
				HotPotato.Compiler.Ir.EventPayloadAccess.Move,
				HotPotato.Compiler.Ir.EventPayloadAccess.Read,
				HotPotato.Compiler.Ir.EventPayloadAccess.Mutable,
			}));
	}

	[Test]
	public void RejectsTwoConsumingEventHandlers()
	{
		var result = new CompilerService().Compile("""
			import Core.Components;
			import Core.Events;
			class Sensor : StatelessComponent { public event List<u8> Changed; }
			class Root : StatelessComponent {
			    [NonBlocking] void First(move List<u8> value) { _ = move value; }
			    [NonBlocking] void Second(move List<u8> value) { _ = move value; }
			    protected override List<ComponentDescription> DescribeChildren() {
			        return [new Sensor { Changed = Event<List<u8>>.Connect(First).Connect(Second) }];
			    }
			}
			""");
		Assert.That(result.Diagnostics.Any(diagnostic => diagnostic.Message.Contains("at most one consuming handler")),
			Is.True, string.Join(Environment.NewLine, result.Diagnostics));
	}

	[Test]
	public void RejectsOwnedEventEmissionWithoutExplicitMove()
	{
		var result = new CompilerService().Compile("""
			import Core.Components;
			class Sensor : StatelessComponent {
			    public event List<u8> Changed;
			    [NonBlocking] void Send() {
			        var data = new List<u8>();
			        _ = Changed.Emit(data);
			    }
			}
			""");
		Assert.That(result.Diagnostics.Any(diagnostic => diagnostic.Message.Contains("must be moved or borrowed")),
			Is.True, string.Join(Environment.NewLine, result.Diagnostics));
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
