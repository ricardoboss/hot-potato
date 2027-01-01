using HotPotato.Syntax.Ast;
using NUnit.Framework;

namespace HotPotato.Syntax.Tests;

public sealed class InterfaceTests
{
	[Test]
	public void ParsesStaticAbstractOperatorContractsAndInheritance()
	{
		var parsed = new HotPotatoParserService().Parse("""
			public interface IAddition<T> {
			    static abstract T operator +(T left, T right);
			}
			public interface INumber<T> : IAddition<T> {
			    static abstract bool operator <(T left, T right);
			    static abstract T operator >>(T left, u32 count);
			}
			""");
		Assert.That(parsed.Diagnostics, Is.Empty, string.Join(Environment.NewLine, parsed.Diagnostics));

		var declarations = AstBuilder.Build(parsed)!.Children;
		Assert.That(declarations.Select(node => node.Kind), Is.EqualTo([AstKind.Interface, AstKind.Interface]));
		var contract = declarations[0].Children.Single(node => node.Kind == AstKind.Operator);
		Assert.That(contract.Value, Is.EqualTo("+"));
		Assert.That(contract.Children.Where(node => node.Kind == AstKind.Modifier).Select(node => node.Value),
			Is.EquivalentTo(["static", "abstract"]));
		var basis = declarations[1].Children.Single(node => node.Kind == AstKind.InterfaceBases).Children.Single();
		Assert.That(basis.Value, Is.EqualTo("IAddition"));
		Assert.That(basis.Children.Single().Children.Single().Value, Is.EqualTo("T"));
		Assert.That(declarations[1].Children.Where(node => node.Kind == AstKind.Operator).Select(node => node.Value),
			Is.EqualTo(["<", ">>"]));
	}

	[Test]
	public void ParsesExternalPrimitiveConformance()
	{
		var parsed = new HotPotatoParserService().Parse("public external struct u32 : IAddition<u32> {}");
		Assert.That(parsed.Diagnostics, Is.Empty, string.Join(Environment.NewLine, parsed.Diagnostics));

		var declaration = AstBuilder.Build(parsed)!.Children.Single();
		Assert.That(declaration.Kind, Is.EqualTo(AstKind.PrimitiveDeclaration));
		Assert.That(declaration.Value, Is.EqualTo("u32"));
		Assert.That(declaration.Children.Single(child => child.Kind == AstKind.InterfaceBases).Children.Single().Value,
			Is.EqualTo("IAddition"));
	}

	[Test]
	public void ParsesUserDefinedOperatorBodies()
	{
		var parsed = new HotPotatoParserService().Parse("""
			struct Pair : IAddition<Pair> {
			    public u32 Value;
			    public static Pair operator +(Pair left, Pair right) {
			        return new Pair { Value = left.Value + right.Value };
			    }
			}
			""");
		Assert.That(parsed.Diagnostics, Is.Empty, string.Join(Environment.NewLine, parsed.Diagnostics));
		var declaration = AstBuilder.Build(parsed)!.Children.Single();
		var implementation = declaration.Children.Single(node => node.Kind == AstKind.Operator);
		Assert.That(implementation.Value, Is.EqualTo("+"));
		Assert.That(implementation.Children.Any(node => node.Kind == AstKind.Block), Is.True);
	}
}
