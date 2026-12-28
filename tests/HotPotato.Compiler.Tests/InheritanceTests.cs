using HotPotato.Syntax;
using NUnit.Framework;

namespace HotPotato.Compiler.Tests;

public sealed class InheritanceTests
{
	[Test]
	public void LeafComponentsInheritAnEmptyDescriptionWithoutGeneratingAChildMethod()
	{
		var result = new CompilerService().Compile("""
			import Core.Components;
			class Leaf : StatelessComponent {}
			class Sensor : StatefulComponent<SensorState> {}
			class SensorState : ComponentState<Sensor, void> {}
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		Assert.That(result.Program!.Functions.Any(function => function.ChildDescriptions), Is.False);
		Assert.That(result.Program.Functions.Any(function => function.Name.EndsWith(".RequestRebuild")), Is.False);
	}

	[Test]
	public void BindsGenericAbstractOverrideAndInheritsEffects()
	{
		var result = new CompilerService().Compile("""
			import Core.Components;
			abstract class Base<T> : ComponentState<Clock, void> {
			    protected override List<ComponentDescription> DescribeChildren() { return []; }
			    [Pure, NonBlocking]
			    public abstract T Read();
			}
			class Clock : StatefulComponent<ClockState> {}
			class ClockState : Base<u32> {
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
			import Core.Components;
			abstract class Base<T, E> : ComponentState<T, E> {
			    protected override List<ComponentDescription> DescribeChildren() { return []; }
			}
			enum ClockError { Unavailable }
			class Infallible : StatefulComponent<InfallibleState> {}
			class InfallibleState : Base<Infallible, void> {}
			class Fallible : StatefulComponent<FallibleState> {}
			class FallibleState : Base<Fallible, ClockError> {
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
			import Core.Components;
			abstract class Base : StatelessComponent {
			    protected override List<ComponentDescription> DescribeChildren() { return []; }
			    public virtual i32 Read() { return 1; }
			    [NonBlocking]
			    public i32 Double() { return Read() * 2; }
			}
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
			import Core.Components;
			abstract class Base : ComponentState<Clock, void> {
			    protected override List<ComponentDescription> DescribeChildren() { return []; }
			    [Pure, NonBlocking]
			    public abstract i32 Read();
			}
			class Clock : StatefulComponent<ClockState> {}
			class ClockState : Base {
			    i32 value = 0;
			    public override i32 Read() {
			        value++;
			        return value;
			    }
			}
			""");
		Assert.That(result.Diagnostics.Any(diagnostic => diagnostic.Code == "HP2012"), Is.True);
	}

	[Test]
	public void ProtectedMethodsAndRebuildAreAccessibleToDerivedComponents()
	{
		var result = new CompilerService().Compile("""
			import Core.Components;
			abstract class Base : StatelessComponent {
			    [NonBlocking] protected virtual i32 Read() { return 1; }
			}
			class Leaf : Base {
			    [NonBlocking] protected override i32 Read() { return 2; }
			    [NonBlocking] public i32 Refresh() { RequestRebuild(); return Read(); }
			}
			class Sensor : StatefulComponent<SensorState> {}
			class SensorState : ComponentState<Sensor, void> {
			    [NonBlocking] public void Refresh() { RequestRebuild(); }
			}
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		Assert.That(result.Program!.Functions.Where(function =>
			function.Name.EndsWith(".RequestRebuild") || function.Name == "Leaf.Read").All(function =>
			!function.DebugCallable), Is.True);
		Assert.That(result.Program.Functions.Select(function => function.Name),
			Does.Contain("Leaf.RequestRebuild").And.Contain("Sensor.RequestRebuild"));
	}

	[Test]
	public void RetainsProtectedSdkMethodReferencedOnlyByEventConnection()
	{
		var result = new CompilerService().Compile("""
			import Core.Components;
			import Core.Events;
			class Leaf : StatelessComponent { public event void Changed; }
			class Root : StatelessComponent {
			    protected override List<ComponentDescription> DescribeChildren() {
			        return [new Leaf { Changed = Event<void>.Connect(RequestRebuild) }];
			    }
			}
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		Assert.That(result.Program!.Functions.Any(function => function.Name == "Root.RequestRebuild"), Is.True);
		Assert.That(result.Program.Functions.Any(function => function.Name == "Leaf.RequestRebuild"), Is.False);
	}

	[TestCase("RequestRebuild();")]
	[TestCase("Leaf.RequestRebuild();")]
	[TestCase("Core.Components.Internal.RequestRebuild();")]
	[TestCase("Leaf.Read();")]
	public void RejectsGlobalCallsToProtectedComponentMethods(string call)
	{
		var result = new CompilerService().Compile($$"""
			import Core.Components;
			class Leaf : StatelessComponent {
			    [NonBlocking] protected void Read() {}
			}
			void Global() { {{call}} }
			""");
		Assert.That(result.Diagnostics.Any(diagnostic => diagnostic.Code == "HP2004"),
			Is.True, string.Join(Environment.NewLine, result.Diagnostics));
	}

	[Test]
	public void RejectsInternalRebuildPrimitiveFromApplicationProject()
	{
		var source = new ProjectSource(
			new SourceText("void Global() { Core.Components.Internal.RequestRebuild(); }", "src/main.hp"),
			"app",
			"App",
			"src/main.hp",
			new HashSet<string>());
		var result = new CompilerService().Compile([source]);
		Assert.That(result.Diagnostics.Any(diagnostic => diagnostic.Code == "HP2004"),
			Is.True, string.Join(Environment.NewLine, result.Diagnostics));
	}

	[Test]
	public void RejectsProtectedAccessFromUnrelatedComponent()
	{
		var result = new CompilerService().Compile("""
			import Core.Components;
			class Leaf : StatelessComponent { protected void Read() {} }
			class Other : StatelessComponent { void Invalid() { Leaf.Read(); } }
			""");
		Assert.That(result.Diagnostics.Any(diagnostic => diagnostic.Code == "HP2004"),
			Is.True, string.Join(Environment.NewLine, result.Diagnostics));
	}

	[TestCase("protected void Global() {}", "only valid on class members")]
	[TestCase("protected class Root {}", "only valid on class members")]
	[TestCase("struct Pair { protected i32 Value; }", "only valid on class members")]
	[TestCase("abstract class B { protected abstract i32 Read(); } " +
		"class A : B { public override i32 Read() { return 1; } }",
		"does not match an overridable")]
	[TestCase("import Core.Components; class Leaf : StatelessComponent { " +
		"public override List<ComponentDescription> DescribeChildren() { return []; } }",
		"does not match an overridable")]
	[TestCase("class Derived : Missing {}", "Unknown or ambiguous base class")]
	[TestCase("abstract class B { public abstract Missing Read(); }", "Unknown type 'Missing'")]
	[TestCase("abstract class A : B {} abstract class B : A {}", "Inheritance cycle")]
	[TestCase("abstract class B<T> {} class A : B {}", "wrong number of type arguments")]
	[TestCase("abstract class B { public abstract i32 Read(); } class A : B {}",
		"must override 'Read'")]
	[TestCase(
		"abstract class B { public abstract i32 Read(); } class A : B { public i32 Read() { return 1; } }",
		"must explicitly override")]
	[TestCase(
		"abstract class B { public abstract i32 Read(); } " +
		"class A : B { public override u32 Read() { return <u32>1; } }",
		"does not match an overridable")]
	[TestCase("class A { public override i32 Read() { return 1; } }", "has no inherited declaration")]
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
