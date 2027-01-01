using HotPotato.Compiler.Ir;
using NUnit.Framework;

namespace HotPotato.Compiler.Tests;

public sealed class FixedArrayTests
{
	[Test]
	public void InfersElementTypesAndConstLengthsFromArrayArguments()
	{
		var result = new CompilerService().Compile("""
			T First<T, N>(borrow T[N] values) where T: copyable where N: const u32 {
			    return values[0];
			}
			u32 Length<T, N>(borrow T[N] values) where T: copyable where N: const u32 { return N; }
			public u32 Answer() {
			    var values = [<u32>42, <u32>7];
			    return First(values);
			}
			const u32 Size = Length([<u8>1, <u8>2, <u8>3]);
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		Assert.That(result.Program!.Globals.Single().Bits, Is.EqualTo(3UL));
		Assert.That(result.Program.Functions.Select(function => function.Name), Does.Contain("First<u32,2>"));
		Assert.That(result.Program.Functions.Select(function => function.Name), Does.Contain("Length<u8,3>"));
	}

	[Test]
	public void ReadsWritesAndDefaultsInlineArrays()
	{
		var result = new CompilerService().Compile("""
			struct Pair { public u16 Value; public u8 Tag; }
			public u32 Answer(u32 index) {
			    Pair[3] values;
			    values[index].Value = 42;
			    return values[index].Value;
			}
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		var operations = result.Program!.Functions.Single().Blocks.SelectMany(block => block.Instructions)
			.OfType<IrInstruction.IndexedCopy>().ToArray();
		Assert.That(operations.Any(operation => operation.Access == IndexedAccess.Store), Is.True);
		Assert.That(operations.All(operation => operation.Length == 3 && operation.ElementSlots == 2), Is.True);
	}

	[Test]
	public void EvaluatesIndexedOperationsAtCompileTime()
	{
		var result = new CompilerService().Compile("""
			u32 Edit(u32 index) {
			    u32[3] values = [1, 2, 3];
			    values[index] = 42;
			    return values[index];
			}
			const u32 Answer = Edit(1);
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		Assert.That(result.Program!.Globals.Single().Bits, Is.EqualTo(42UL));
	}

	[Test]
	public void MovesKnownOwnedElementsAndReinitializesTheMovedRegion()
	{
		var result = new CompilerService().Compile("""
			public u32 Answer() {
			    string[2] values = ["one", "two"];
			    var first = move values[0];
			    values[0] = "new";
			    var both = move values;
			    return first.ByteLength + both[0].ByteLength + both[1].ByteLength;
			}
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
	}

	[Test]
	public void ForwardsSymbolicConstLengthsAndBorrowsOwnedArrays()
	{
		var result = new CompilerService().Compile("""
			u32 Size<T, N>(borrow T[N] values) where N: const u32 { return values.Length; }
			u32 Forward<T, M>(borrow T[M] values) where M: const u32 { return Size(values); }
			public u32 Answer() {
			    string[2] values = ["one", "two"];
			    return Forward(values);
			}
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		Assert.That(result.Program!.Functions.Select(function => function.Name), Does.Contain("Size<string,2>"));
	}

	[Test]
	public void AllowsDisjointConstantBorrowsAndMoves()
	{
		var result = new CompilerService().Compile("""
			void Mutate(borrow mutable List<u8> a, borrow mutable List<u8> b) {
			    a.Add(1);
			    b.Add(2);
			}
			public u32 Answer() {
			    List<u8>[2] values = [new List<u8>(), new List<u8>()];
			    Mutate(values[0], values[1]);
			    var first = move values[0];
			    return first.Length + values[1].Length;
			}
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
	}

	[Test]
	public void MovesOwnedElementsInSymbolicallyCheckedGenericBodies()
	{
		var result = new CompilerService().Compile("""
			T Take<T, N>(move T[N] values) where N: const u32 {
			    return move values[0];
			}
			public u32 Answer() {
			    string[2] values = ["one", "two"];
			    var first = Take(move values);
			    return first.ByteLength;
			}
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
	}

	[Test]
	public void ChecksScalarOperationsOnSymbolicArrayElements()
	{
		var result = new CompilerService().Compile("""
			u32 Increment<N>(borrow u32[N] data) where N: const u32 { return data[0] + 1; }
			const u32 Answer = Increment([<u32>41]);
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		Assert.That(result.Program!.Globals.Single().Bits, Is.EqualTo(42UL));
	}

	[Test]
	public void RejectsADoubleMoveInAnUnusedSymbolicArrayBody()
	{
		var result = new CompilerService().Compile("""
			void Invalid<T, N>(move T[N] values) where N: const u32 {
			    var first = move values[0];
			    var again = move values[0];
			    _ = move first;
			    _ = move again;
			}
			""");
		Assert.That(result.Diagnostics.Any(diagnostic => diagnostic.Code == "HP2002" &&
		                                                 diagnostic.Message.Contains("was moved")), Is.True);
	}

	[Test]
	public void BorrowsOwnedElementsAtVariableIndices()
	{
		var result = new CompilerService().Compile("""
			public u32 Read(u32 index) {
			    string[2] values = ["one", "two"];
			    return values[index].ByteLength;
			}
			public u32 Append(u32 index) {
			    List<u8>[2] lists = [new List<u8>(), new List<u8>()];
			    lists[index].Add(42);
			    return lists[index].Length;
			}
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		Assert.That(result.Program!.Functions.SelectMany(function => function.Blocks)
			.SelectMany(block => block.Instructions).OfType<IrInstruction.IndexedCopy>()
			.Any(operation => operation.Access == IndexedAccess.Borrow), Is.True);
	}

	[TestCase("""void F(u32 index) { string[2] values = ["a", "b"]; var taken = move values[index]; _ = move taken; }""")]
	[TestCase("""void F() { string[2] values = ["a", "b"]; var taken = move values[0]; _ = move taken; _ = move values; }""")]
	[TestCase("""u32 F() { string[2] values = ["a", "b"]; var taken = move values[0]; _ = move taken; return values[0].ByteLength; }""")]
	[TestCase("void G(borrow mutable List<u8> a, borrow List<u8> b) { a.Add(1); _ = b.Length; } void F(u32 index) { List<u8>[2] values = [new List<u8>(), new List<u8>()]; G(values[index], values[1]); }")]
	[TestCase("u32 F() { u32[2] x = [1]; return x[0]; }")]
	[TestCase("u32 F() { u32[2] x = [1, 2]; return x[2]; }")]
	[TestCase("u32 F() { const u32[2] x = [1, 2]; x[0] = 3; return x[0]; }")]
	[TestCase("u32 F<T, N>(borrow T[N] a, borrow T[N] b) where T: copyable where N: const u32 { return N; } u32 G() { return F([1, 2], [1]); }")]
	[TestCase("u32 F<T, N>(borrow T[N] a, borrow T[N] b) where T: copyable where N: const u32 { return N; } u32 G() { return F([<u8>1], [<u16>1]); }")]
	public void RejectsInvalidArrayShapesAndAccess(string source)
	{
		Assert.That(new CompilerService().Compile(source).Succeeded, Is.False);
	}
}
