using HotPotato.Compiler.Ir;
using HotPotato.Compiler.Types;
using NUnit.Framework;

namespace HotPotato.Compiler.Tests;

public sealed class OwnedAggregateTests
{
	[Test]
	public void OwnedEnumKeepsHandlesSeparateFromPackedScalarPayload()
	{
		var result = new CompilerService().Compile("""
			enum Choice { Bytes(List<u8> value), Number(u64 value), Empty }
			Choice Make(bool bytes) {
			    if (bytes) {
			        var data = new List<u8>();
			        return Choice.Bytes(move data);
			    }
			    return Choice.Number(42);
			}
			public u32 Answer(bool bytes) {
			    var choice = Make(bytes);
			    return match move choice {
			        Bytes(data) => data.Length,
			        Number(_) => 42,
			        Empty => 0,
			    };
			}
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		Assert.That(result.Program!.Functions.Single(function => function.Name == "Make").ReturnLayout,
			Is.EqualTo(new[] { PrimitiveType.U8, PrimitiveType.U64, PrimitiveType.OptionalListHandle }));
		Assert.That(result.Program.Functions.SelectMany(function => function.Blocks)
			.SelectMany(block => block.Instructions).OfType<IrInstruction.Convert>()
			.Any(conversion => conversion.Target.Type == PrimitiveType.OptionalListHandle), Is.True);
	}

	[Test]
	public void OwnsAndReleasesNestedStructsAndEnumCases()
	{
		var result = new CompilerService().Compile("""
			import Core.Events;
			struct Packet { public List<u8> Data; public u32 Code; }
			Packet Make() { return new Packet { Data = new List<u8>(), Code = 42 }; }
			Result<void, Rejected<List<u8>, EventError>> Send() {
			    var data = new List<u8>();
			    return Error(new Rejected<List<u8>, EventError> {
			        Error = EventError.QueueFull,
			        Payload = move data,
			    });
			}
			void Consume(move Packet value) { _ = move value; }
			public u32 Answer() {
			    var packet = Make();
			    Consume(move packet);
			    _ = Send();
			    return 42;
			}
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		Assert.That(result.Program!.Functions.Single(function => function.Name == "Send").ReturnLayout,
			Is.EqualTo(new[] { PrimitiveType.U8, PrimitiveType.U8, PrimitiveType.OptionalListHandle }));
	}

	[Test]
	public void SupportsDisjointBorrowsAndMovesFromOwnedStructFields()
	{
		var result = new CompilerService().Compile("""
			struct Packet { public List<u8> First; public List<u8> Second; public u32 Code; }
			void Fill(borrow mutable List<u8> first, borrow mutable List<u8> second) {
			    first.Add(1);
			    second.Add(2);
			}
			public u32 Answer() {
			    var packet = new Packet {
			        First = new List<u8>(),
			        Second = new List<u8>(),
			        Code = 40,
			    };
			    Fill(borrow mutable packet.First, borrow mutable packet.Second);
			    var first = move packet.First;
			    return first.Length + packet.Second.Length + packet.Code;
			}
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
	}

	[TestCase("var first = move packet.First; _ = move packet.First; _ = move first;")]
	[TestCase("var first = move packet.First; _ = move packet; _ = move first;")]
	[TestCase("Fill(borrow mutable packet.First, borrow mutable packet.First);")]
	[TestCase("Inspect(borrow packet, borrow mutable packet.First);")]
	[TestCase("if (true) { _ = move packet.First; } _ = move packet;")]
	public void RejectsOverlappingBorrowsAndUnequalPartialMoves(string statement)
	{
		var result = new CompilerService().Compile($$"""
			struct Packet { public List<u8> First; public List<u8> Second; }
			void Fill(borrow mutable List<u8> first, borrow mutable List<u8> second) {}
			void Inspect(borrow Packet packet, borrow mutable List<u8> first) {}
			void Test(move Packet packet) { {{statement}} }
			""");
		Assert.That(result.Diagnostics.Select(diagnostic => diagnostic.Code), Does.Contain("HP2002"));
	}

	[Test]
	public void OrdinaryMatchBorrowsAndInfersMutableAccess()
	{
		var result = new CompilerService().Compile("""
			enum Choice { Bytes(List<u8> data) }
			u32 Append(borrow mutable List<u8> data) { data.Add(1); return data.Length; }
			public u32 Answer() {
			    var choice = Choice.Bytes(new List<u8>());
			    var first = match choice { Bytes(data) => data.Length };
			    var second = match choice { Bytes(data) => Append(borrow mutable data) };
			    var third = match move choice { Bytes(data) => data.Length };
			    return first + second + third;
			}
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
	}

	[TestCase("u32 Consume(move List<u8> data) { return data.Length; } " +
		"u32 F(move Choice value) { return match value { Bytes(data) => Consume(move data) }; }")]
	[TestCase("u32 Append(borrow mutable List<u8> data) { data.Add(1); return data.Length; } " +
		"u32 F(borrow Choice value) { return match value { Bytes(data) => Append(borrow mutable data) }; }")]
	public void RejectsMovingFromBorrowedPatternsAndMutatingReadonlySubjects(string source)
	{
		var result = new CompilerService().Compile("enum Choice { Bytes(List<u8> data) } " + source);
		Assert.That(result.Succeeded, Is.False);
		Assert.That(result.Diagnostics.Select(diagnostic => diagnostic.Code), Does.Contain("HP2002").Or.Contain("HP2009"));
	}

	[TestCase("struct Packet { public List<u8> Data; } void F(Packet packet) {}")]
	[TestCase("enum Choice { Bytes(List<u8> data) } void F(move Choice value) { var copied = value; }")]
	[TestCase("enum Choice { Bytes(List<u8> data) } void F(move Choice value) { _ = move value; _ = move value; }")]
	public void RejectsImplicitCopyOrUseAfterMove(string source)
	{
		Assert.That(new CompilerService().Compile(source).Diagnostics.Select(diagnostic => diagnostic.Code),
			Does.Contain("HP2002"));
	}
}
