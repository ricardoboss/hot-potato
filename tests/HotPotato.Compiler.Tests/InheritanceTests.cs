using NUnit.Framework;

namespace HotPotato.Compiler.Tests;

public sealed class InheritanceTests
{
	[Test]
	public void BindsGenericAbstractOverrideAndInheritsEffects()
	{
		var result = new CompilerService().Compile("""
			abstract class Base<T> {
			    [Pure, NonBlocking]
			    public abstract T Read();
			}
			[Stateful]
			class Clock : Base<u32> {
			    public override u32 Read() {
			        return <u32>42;
			    }
			}
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		Assert.That(result.Program!.Functions.Single(function => function.Name == "Clock.Read").NonBlocking,
			Is.True);
	}

	[Test]
	public void InheritsVirtualInitializerWithVoidAndApplicationErrorTypes()
	{
		var result = new CompilerService().Compile("""
			abstract class Base<E> {
			    [Initialize, NonBlocking]
			    public virtual Result<void, E> Initialize() { return Ok(); }
			}
			enum ClockError { Unavailable }
			[Stateless]
			class Infallible : Base<void> {}
			[Stateless]
			class Fallible : Base<ClockError> {
			    public override Result<void, ClockError> Initialize() { return Error(ClockError.Unavailable); }
			}
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		var infallible = result.Program!.Functions.Single(function => function.Name == "Infallible.Initialize");
		var fallible = result.Program.Functions.Single(function => function.Name == "Fallible.Initialize");
		Assert.That(infallible.Initializer!.Cases, Is.Empty);
		Assert.That(fallible.Initializer!.Cases, Is.EqualTo(new[] { "Unavailable" }));
	}

	[Test]
	public void InheritedMethodCallsConcreteOverride()
	{
		var result = new CompilerService().Compile("""
			abstract class Base {
			    public virtual i32 Read() { return 1; }
			    [NonBlocking]
			    public i32 Double() { return Read() * 2; }
			}
			[Stateless]
			class Derived : Base {
			    public override i32 Read() { return 21; }
			}
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		var caller = result.Program!.Functions.Single(function => function.Name == "Derived.Double");
		Assert.That(caller.Blocks.SelectMany(block => block.Instructions)
			.OfType<HotPotato.Compiler.Ir.IrInstruction.Call>()
			.Single().Function, Is.EqualTo("Derived.Read"));
	}

	[Test]
	public void InheritedPureContractRejectsStateMutation()
	{
		var result = new CompilerService().Compile("""
			abstract class Base {
			    [Pure, NonBlocking]
			    public abstract i32 Read();
			}
			[Stateful]
			class Clock : Base {
			    i32 value = 0;
			    public override i32 Read() {
			        value++;
			        return value;
			    }
			}
			""");
		Assert.That(result.Diagnostics.Any(diagnostic => diagnostic.Code == "HP2012"), Is.True);
	}

	[TestCase("class Derived : Missing {}", "Unknown or ambiguous base class")]
	[TestCase("abstract class B { public abstract Missing Read(); }", "Unknown type 'Missing'")]
	[TestCase("abstract class A : B {} abstract class B : A {}", "Inheritance cycle")]
	[TestCase("abstract class B<T> {} [Stateful] class A : B {}", "wrong number of type arguments")]
	[TestCase("abstract class B { public abstract i32 Read(); } [Stateful] class A : B {}",
		"must override 'Read'")]
	[TestCase(
		"abstract class B { public abstract i32 Read(); } [Stateful] class A : B { public i32 Read() { return 1; } }",
		"must explicitly override")]
	[TestCase(
		"abstract class B { public abstract i32 Read(); } " +
		"[Stateful] class A : B { public override u32 Read() { return <u32>1; } }",
		"does not match an overridable")]
	[TestCase("[Stateful] class A { public override i32 Read() { return 1; } }", "has no inherited declaration")]
	public void RejectsInvalidOverridesAndInheritance(string source, string message)
	{
		var result = new CompilerService().Compile(source);
		Assert.That(result.Succeeded, Is.False);
		Assert.That(
			result.Diagnostics.Any(diagnostic => diagnostic.Message.Contains(message, StringComparison.Ordinal)),
			Is.True,
			string.Join(Environment.NewLine, result.Diagnostics));
	}
}
