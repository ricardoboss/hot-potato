using HotPotato.Compiler.Ir;
using HotPotato.Syntax;
using NUnit.Framework;

namespace HotPotato.Compiler.Tests;

public sealed class ListOwnershipTests
{
	[Test]
	public void BindsOwnedListsAndCallScopedBorrows()
	{
		var result = new CompilerService().Compile("""
			List<u32> Create() {
			    var values = new List<u32>();
			    values.Add(10);
			    return move values;
			}
			u32 Read(borrow List<u32> values) { return values[0]; }
			void Push(borrow mutable List<u32> values) { values.Add(32); }
			public u32 Answer() {
			    var values = Create();
			    Push(values);
			    return Read(values) + values[1];
			}
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		Assert.That(result.Program!.Functions.SelectMany(function => function.Blocks)
			.SelectMany(block => block.Instructions).OfType<IrInstruction.ReleaseList>().Count(), Is.EqualTo(1));
	}

	[Test]
	public void InfersNamedAndTemporaryBorrowsButKeepsExplicitMove()
	{
		var result = new CompilerService().Compile("""
			void Push({borrow mutable List<u32> values}) { values.Add(1); }
			u32 Read(borrow List<u32> values) { return values.Length; }
			void Consume(move List<u32> values) { _ = values.Length; }
			public u32 Answer() {
			    var values = new List<u32>();
			    Push(values: values);
			    var length = Read(values) + Read([]);
			    Consume(move values);
			    return length;
			}
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
	}

	[Test]
	public void DoesNotMarkAnIncorrectBorrowAsRedundant()
	{
		var result = new CompilerService().Compile("""
			void Push(borrow mutable List<u32> a) {}
			void F() { var a = new List<u32>(); Push(borrow a); }
			""", reportEditorHints: true);
		Assert.That(result.Diagnostics.Any(diagnostic => diagnostic.Code == EditorDiagnosticCodes.RedundantBorrow),
			Is.False);
		Assert.That(result.Diagnostics.Any(diagnostic => diagnostic.Message.Contains("A mutable borrow is required")),
			Is.True);
	}

	[Test]
	public void RejectsListAllocationAndObservableMutationInRestrictedEffects()
	{
		var allocating = new CompilerService().Compile("[NoAlloc] void F() { var a = new List<u32>(); _ = a.Length; }");
		Assert.That(allocating.Diagnostics.Any(diagnostic => diagnostic.Code == "HP2012"), Is.True);
		var mutating = new CompilerService().Compile("[Pure] void F(borrow mutable List<u32> a) { a.Add(1); }");
		Assert.That(mutating.Diagnostics.Any(diagnostic => diagnostic.Code == "HP2012"), Is.True);
	}

	[TestCase("u32 F() { var a = new List<u32>(); var b = a; return b.Length; }",
		"Use 'move' to transfer ownership")]
	[TestCase("u32 F() { var a = new List<u32>(); var b = move a; return a.Length + b.Length; }",
		"was moved")]
	[TestCase("void F(borrow List<u32> a) { a.Add(1); }", "Cannot mutate a read-only list")]
	[TestCase("void F(List<u32> a) { _ = a.Length; }", "require move or borrow")]
	[TestCase("void Pair(borrow List<u32> a, borrow mutable List<u32> b) { b.Add(a.Length); } " +
		"void F() { var a = new List<u32>(); Pair(a, a); }", "Conflicting borrow")]
	[TestCase("u32 F(bool condition) { var a = new List<u32>(); if (condition) { _ = move a; } return a.Length; }",
		"different ownership states")]
	[TestCase("void Consume(move List<u32> a) { _ = a.Length; } " +
		"void F() { var a = new List<u32>(); Consume(a); }", "Use 'move' to transfer ownership")]
	[TestCase("void Consume(move List<u32> a) { _ = a.Length; } " +
		"void F() { var a = new List<u32>(); Consume(borrow a); }",
		"This expression requires ownership, not a borrow. Use 'move' to transfer ownership")]
	[TestCase("void Consume(move List<u32> a) { _ = a.Length; } " +
		"void F(borrow List<u32> a) { Consume(a); }", "Borrowed value 'a' cannot transfer ownership")]
	[TestCase("void Consume(move List<u32> a) { _ = a.Length; } " +
		"void F(borrow List<u32> a) { Consume(borrow a); }", "Borrowed value 'a' cannot transfer ownership")]
	[TestCase("enum Choice { Reject(List<u32> value) } " +
		"Choice F() { var a = new List<u32>(); return Reject(borrow a); }",
		"This expression requires ownership, not a borrow. Use 'move' to transfer ownership")]
	[TestCase("struct Packet { public List<u32> Data; } " +
		"List<u32> F(move Packet packet) { return packet.Data; }", "Owned field 'Data' cannot be copied")]
	[TestCase("struct Packet { public List<u32> Data; } " +
		"List<u32> F(borrow Packet packet) { return packet.Data; }", "Borrowed value 'packet' cannot transfer ownership")]
	[TestCase("u32 F() { var a = new List<u32>(); return a; }", "Cannot convert")]
	[TestCase("void Push(borrow mutable List<u32> a) {} " +
		"void F() { var a = new List<u32>(); Push(borrow a); }", "A mutable borrow is required")]
	[TestCase("void Push(borrow mutable List<u32> a) {} " +
		"void F() { var a = new List<u32>(); Push(move a); }", "A mutable borrow is required")]
	[TestCase("List<u64> F() { return new List<u32>(); }", "Cannot convert")]
	public void RejectsInvalidOwnership(string source, string message)
	{
		var result = new CompilerService().Compile(source);
		Assert.That(result.Succeeded, Is.False);
		Assert.That(result.Diagnostics.Any(diagnostic => diagnostic.Message.Contains(message, StringComparison.Ordinal)),
			Is.True, string.Join(Environment.NewLine, result.Diagnostics));
	}
}
