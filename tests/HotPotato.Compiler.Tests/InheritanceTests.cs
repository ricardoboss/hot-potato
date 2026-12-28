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
		"abstract class B { public abstract i32 Read(); } [Stateful] class A : B { public override u32 Read() { return <u32>1; } }",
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
