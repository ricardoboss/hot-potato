using HotPotato.Syntax.Ast;
using NUnit.Framework;

namespace HotPotato.Syntax.Tests;

public sealed class EventSyntaxTests
{
	[Test]
	public void FirstClassEventIsASeparateTypedDeclaration()
	{
		var result = new HotPotatoParserService().Parse("class Sensor { public event Sample Changed; }");
		Assert.That(result.Succeeded, Is.True, string.Join(Environment.NewLine, result.Diagnostics));
		var member = AstBuilder.Build(result)!.Children.Single().Children.Single(child => child.Kind == AstKind.Event);
		Assert.That(member.Value, Is.EqualTo("Changed"));
		Assert.That(member.Children.Single(child => child.Kind == AstKind.Type).Value, Is.EqualTo("Sample"));
		Assert.That(member.Children.Single(child => child.Kind == AstKind.Visibility).Value, Is.EqualTo("public"));
	}

	[Test]
	public void GenericStaticReceiverRetainsItsPayloadType()
	{
		var result = new HotPotatoParserService().Parse("""
			void Bind() { var device = new Sensor { Changed = Event<Sample>.Connect(OnSample) }; }
			""");
		Assert.That(result.Succeeded, Is.True, string.Join(Environment.NewLine, result.Diagnostics));
		var declaration = AstBuilder.Build(result)!.Children.Single();
		var variable = declaration.Children.Single(child => child.Kind == AstKind.Block).Children.Single();
		var initializer = variable.Children.Single(child => child.Kind == AstKind.New)
			.Children.Single(child => child.Kind == AstKind.ObjectInitializer).Children.Single();
		var member = initializer.Children.Single().Children[0];
		Assert.That(member.Kind, Is.EqualTo(AstKind.MemberAccess));
		Assert.That(member.Value, Is.EqualTo("Connect"));
		var receiver = member.Children.Single();
		Assert.That(receiver.Kind, Is.EqualTo(AstKind.Type));
		Assert.That(receiver.Value, Is.EqualTo("Event"));
		Assert.That(receiver.Children.Single().Children.Single().Value, Is.EqualTo("Sample"));
	}

	[TestCase("class Sensor { event Sample Changed = null; }")]
	[TestCase("class Sensor { event Sample Changed { get; init; } }")]
	public void EventDoesNotHaveAnOrdinaryInitializer(string source)
	{
		Assert.That(new HotPotatoParserService().Parse(source).Succeeded, Is.False);
	}
}
