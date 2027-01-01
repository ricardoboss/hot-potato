using HotPotato.Compiler.Ir;
using HotPotato.Compiler.Types;
using NUnit.Framework;

namespace HotPotato.Compiler.Tests;

public sealed class GenericFunctionTests
{
	[Test]
	public void SpecializesOnlyDemandedConcreteCombinationsAndReusesThem()
	{
		var result = new CompilerService().Compile("""
			T Choose<T>(bool first, T a, T b) where T: copyable {
			    if (first) return a;
			    return b;
			}
			T Unused<T>(T value) where T: copyable { return value; }
			public u16 Answer() {
			    var a = Choose(true, <u8>42, <u16>13);
			    return Choose<u16>(true, a, <u8>5);
			}
			public i16 Signed() { return Choose(false, <i8>7, <u8>42); }
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		var functions = result.Program!.Functions;
		Assert.That(functions.Select(function => function.Name),
			Is.EquivalentTo(new[] { "Choose<u16>", "Choose<i16>", "Answer", "Signed", }));
		var calls = functions.Single(function => function.Name == "Answer").Blocks
			.SelectMany(block => block.Instructions).OfType<IrInstruction.Call>();
		Assert.That(calls.Select(call => call.Function), Is.EqualTo(new[] { "Choose<u16>", "Choose<u16>", }));
		Assert.That(functions.Single(function => function.Name == "Choose<i16>").ReturnLayout,
			Is.EqualTo(new[] { PrimitiveType.I16, }));
	}

	[Test]
	public void SpecializesGenericCallsInConstantInitializers()
	{
		var result = new CompilerService().Compile("""
			T Identity<T>(T value) where T: copyable { return value; }
			const u32 Answer = Identity(<u32>42);
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		Assert.That(result.Program!.Globals.Single().Bits, Is.EqualTo(42UL));
	}

	[Test]
	public void CopiesInlineStructsAndNestedGenericCalls()
	{
		var result = new CompilerService().Compile("""
			struct Pair { public u32 Value; }
			T Identity<T>(T value) where T: copyable { return value; }
			T Again<T>(T value) where T: copyable { return Identity(value); }
			public u32 Answer() {
			    var pair = new Pair { Value = 42 };
			    var returned = Again(pair);
			    return returned.Value;
			}
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		Assert.That(result.Program!.Functions.Select(function => function.Name),
			Is.EquivalentTo(new[] { "Again<Pair>", "Identity<Pair>", "Answer", }));
	}

	[Test]
	public void SpecializesAndForwardsCompileTimeConstantArguments()
	{
		var result = new CompilerService().Compile("""
			u32 Add<N>(u32 value) where N: const u32 { return value + N; }
			u32 Forward<N>(u32 value) where N: const u32 { return Add<N>(value); }
			const u32 Answer = Forward<2>(40);
			public u32 Other() { return Forward<3>(39); }
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		Assert.That(result.Program!.Globals.Single().Bits, Is.EqualTo(42UL));
		Assert.That(result.Program.Functions.Select(function => function.Name),
			Is.EquivalentTo(new[] { "Add<2>", "Add<3>", "Forward<2>", "Forward<3>", "Other", }));
	}

	[Test]
	public void SpecializationOrderPreservesMixedTypeAndConstArguments()
	{
		var result = new CompilerService().Compile("""
			T Choose<N, T>(T a, T b) where N: const u32 where T: copyable {
			    if (N == 0) return a;
			    return b;
			}
			const u16 Answer = Choose<0, u16>(42, 0);
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		Assert.That(result.Program!.Globals.Single().Bits, Is.EqualTo(42UL));
		Assert.That(result.Program.Functions.Single().Name, Is.EqualTo("Choose<0,u16>"));
	}

	[Test]
	public void SpecializesVirtualMethodsForTheConcreteReceiver()
	{
		var result = new CompilerService().Compile("""
			import Core.Components;
			abstract class Base : StatelessComponent {
			    public virtual T Choose<T>(T a, T b) where T: copyable { return a; }
			    public u32 Read() { return Choose(<u32>1, <u32>42); }
			}
			class Derived : Base {
			    public override U Choose<U>(U a, U b) where U: copyable { return b; }
			}
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		var program = result.Program!;
		var call = program.Functions.Single(function => function.Name == "Derived.Read").Blocks
			.SelectMany(block => block.Instructions).OfType<IrInstruction.Call>().Single();
		Assert.That(call.Function, Is.EqualTo("Derived.Choose<u32>"));
		Assert.That(program.Components.Single().Methods, Does.Contain("Derived.Choose<u32>"));
	}

	[Test]
	public void RejectsMismatchedGenericOverrideConstraints()
	{
		var result = new CompilerService().Compile("""
			import Core.Components;
			abstract class Base : StatelessComponent {
			    public abstract T Identity<T>(T value) where T: copyable;
			}
			class Derived : Base {
			    public override U Identity<U>(U value) where U: defaultable { return value; }
			}
			""");
		Assert.That(result.Diagnostics.Any(diagnostic =>
			diagnostic.Code == "HP2002" && diagnostic.Message.Contains("overridable inherited declaration")), Is.True);
	}

	[Test]
	public void ComposesAndChecksIntrinsicConstraints()
	{
		var result = new CompilerService().Compile("""
			struct Pair { public u32 Value; }
			T Identity<T>(T value) where T: copyable, struct, defaultable { return value; }
			T Again<T>(T value) where T: copyable, struct, defaultable { return Identity(value); }
			public u32 Answer() {
			    var pair = new Pair { Value = 42 };
			    var returned = Again(pair);
			    return returned.Value;
			}
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
	}

	[TestCase("T Identity<T>(T a) where T: copyable, struct { return a; } void F() { _ = Identity(<u32>42); }")]
	[TestCase("T Identity<T>(T a) where T: copyable, enum { return a; } void F() { _ = Identity(<u32>42); }")]
	[TestCase("T Identity<T>(T a) where T: copyable, defaultable { return a; } T Other<T>(T a) where T: copyable { return Identity(a); }")]
	public void RejectsArgumentsOrSymbolicTypesWithoutRequiredConstraints(string source)
	{
		var result = new CompilerService().Compile(source);
		Assert.That(result.Succeeded, Is.False);
		Assert.That(result.Diagnostics.Any(diagnostic =>
			diagnostic.Code == "HP2002" && diagnostic.Message.Contains("constraint")), Is.True);
	}

	[TestCase("T Identity<T>(T a) where T: copyable where T: defaultable { return a; }", "HP1006")]
	[TestCase("T Identity<T>(T a) where T: copyable where U: defaultable { return a; }", "HP1006")]
	[TestCase("u32 Add<N>(u32 value) where N: const u32 { return value + N; } void F() { _ = Add(1); }", "HP2005")]
	[TestCase("u8 Add<N>(u8 value) where N: const u8 { return value + N; } void F() { _ = Add<256>(1); }", "HP2010")]

	[TestCase("T Add<T>(T a, T b) where T: copyable { return a + b; }", "HP2002")]
	[TestCase("""T Copy<T>(T a) where T: copyable { return a; } void F() { _ = Copy("owned"); }""", "HP2002")]
	[TestCase("T First<T>(T a, T b) where T: copyable { return a; } void F() { _ = First(<i64>1, <u64>2); }", "HP2002")]
	[TestCase("T Choose<T>(T value) where T: copyable { return value; } void F() { _ = Choose<u8, u16>(1); }", "HP2005")]
	public void RejectsInvalidDefinitionsAndSpecializations(string source, string code)
	{
		var result = new CompilerService().Compile(source);
		Assert.That(result.Succeeded, Is.False);
		Assert.That(result.Diagnostics.Select(diagnostic => diagnostic.Code), Does.Contain(code));
	}
}
