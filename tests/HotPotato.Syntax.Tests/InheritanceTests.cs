using HotPotato.Syntax.Ast;
using NUnit.Framework;

namespace HotPotato.Syntax.Tests;

public sealed class InheritanceTests
{
	[Test]
	public void PreservesAbstractClassAndMethod()
	{
		var source = """
			public abstract class ComponentState<T> {
				[Pure, NonBlocking]
				protected abstract List<ComponentDescription> DescribeChildren();
			}
			""";
		var result = new HotPotatoParserService().Parse(source);
		Assert.That(result.Succeeded, Is.True, string.Join(Environment.NewLine, result.Diagnostics));
		var declaration = AstBuilder.Build(result)!.Children.Single();
		Assert.That(declaration.Kind, Is.EqualTo(AstKind.Class));
		Assert.That(declaration.Value, Is.EqualTo("ComponentState"));
		Assert.That(declaration.Children.Any(c => c is { Kind: AstKind.Modifier, Value: "abstract", }), Is.True);
		var method = declaration.Children.Single(c => c.Kind == AstKind.Function);
		Assert.That(method.Value, Is.EqualTo("DescribeChildren"));
		Assert.That(method.Children.Any(c => c is { Kind: AstKind.Visibility, Value: "protected", }), Is.True);
		Assert.That(method.Children.Any(c => c is { Kind: AstKind.Modifier, Value: "abstract", }), Is.True);
		Assert.That(method.Children.Any(c => c.Kind == AstKind.Block), Is.False);
	}

	[Test]
	public void PreservesGenericBaseAndOverride()
	{
		var source = """
			class ClockState : Core.Components.ComponentState<Clock> {
				protected override List<ComponentDescription> DescribeChildren() {
					return move children;
				}
			}
			""";
		var result = new HotPotatoParserService().Parse(source);
		Assert.That(result.Succeeded, Is.True, string.Join(Environment.NewLine, result.Diagnostics));
		var declaration = AstBuilder.Build(result)!.Children.Single();
		var baseClass = declaration.Children.Single(c => c.Kind == AstKind.BaseClass);
		Assert.That(baseClass.Value, Is.EqualTo("Core.Components.ComponentState"));
		Assert.That(baseClass.Children.Single().Children.Single().Value, Is.EqualTo("Clock"));
		var method = declaration.Children.Single(c => c.Kind == AstKind.Function);
		Assert.That(method.Children.Any(c => c is { Kind: AstKind.Modifier, Value: "override", }), Is.True);
		Assert.That(method.Children.Any(c => c.Kind == AstKind.Block), Is.True);
	}

	[Test]
	public void PreservesVirtualMethodWithBody()
	{
		var result = new HotPotatoParserService().Parse("abstract class Base { public virtual void Run() {} }");
		Assert.That(result.Succeeded, Is.True);
		var method = AstBuilder.Build(result)!.Children.Single().Children
			.Single(child => child.Kind == AstKind.Function);
		Assert.That(method.Children.Any(child => child is { Kind: AstKind.Modifier, Value: "virtual", }), Is.True);
		Assert.That(method.Children.Any(child => child.Kind == AstKind.Block), Is.True);
	}

	[TestCase("class Clock : First, Second {}")]
	[TestCase("struct Clock : Base {}")]
	[TestCase("abstract class Base { abstract void Run() {} }")]
	[TestCase("class Clock : Base { override void Run(); }")]
	public void RejectsInvalidInheritanceSyntax(string source)
	{
		Assert.That(new HotPotatoParserService().Parse(source).Succeeded, Is.False);
	}
}
