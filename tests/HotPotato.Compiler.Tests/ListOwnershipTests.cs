using HotPotato.Compiler.Ir;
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
			    Push(borrow mutable values);
			    return Read(borrow values) + values[1];
			}
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		Assert.That(result.Program!.Functions.SelectMany(function => function.Blocks)
			.SelectMany(block => block.Instructions).OfType<IrInstruction.ReleaseList>().Count(), Is.EqualTo(1));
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
		"must be moved or borrowed")]
	[TestCase("u32 F() { var a = new List<u32>(); var b = move a; return a.Length + b.Length; }",
		"was moved")]
	[TestCase("void F(borrow List<u32> a) { a.Add(1); }", "Cannot mutate a read-only list")]
	[TestCase("void F(List<u32> a) { _ = a.Length; }", "require move or borrow")]
	[TestCase("void Pair(borrow List<u32> a, borrow mutable List<u32> b) { b.Add(a.Length); } " +
		"void F() { var a = new List<u32>(); Pair(borrow a, borrow mutable a); }", "Conflicting borrow")]
	[TestCase("u32 F(bool condition) { var a = new List<u32>(); if (condition) { _ = move a; } return a.Length; }",
		"different ownership states")]
	[TestCase("List<u64> F() { return new List<u32>(); }", "Cannot convert")]
	public void RejectsInvalidOwnership(string source, string message)
	{
		var result = new CompilerService().Compile(source);
		Assert.That(result.Succeeded, Is.False);
		Assert.That(result.Diagnostics.Any(diagnostic => diagnostic.Message.Contains(message, StringComparison.Ordinal)),
			Is.True, string.Join(Environment.NewLine, result.Diagnostics));
	}
}
