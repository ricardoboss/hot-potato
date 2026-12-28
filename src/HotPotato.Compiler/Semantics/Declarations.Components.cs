using HotPotato.Compiler.Types;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed partial class Declarations
{
	public Dictionary<string, ComponentSymbol> Components { get; } = new(StringComparer.Ordinal);

	private void CollectComponent(AstNode node, SourceScope? scope)
	{
		var declaredMethods = node.Children.Where(child => child.Kind == AstKind.Function).ToList();
		var usesInheritance = HasModifier(node, "abstract") ||
		                      node.Children.Any(child => child.Kind == AstKind.BaseClass) ||
		                      declaredMethods.Any(method =>
			                      HasModifier(method, "abstract") ||
			                      HasModifier(method, "override") ||
			                      HasModifier(method, "virtual"));
		var contracts = usesInheritance ? BindClassMethods(node, scope) : null;

		if (usesInheritance && contracts is null)
			return;

		if (HasModifier(node, "abstract"))
		{
			if (node.Children.Any(child => child.Kind is AstKind.Field or AstKind.Property or AstKind.Constructor))
				Unsupported(node, "Concrete storage on abstract classes");

			return;
		}

		var attributes = node.Children.Where(child => child.Kind == AstKind.Attributes)
			.SelectMany(child => child.Children)
			.Select(child => child.Value)
			.ToList();

		if (attributes is not ["Stateful" or "Stateless"])
		{
			Unsupported(node, "Ordinary classes");

			return;
		}

		if (node.Children.Any(child => child.Kind is AstKind.GenericParameters or AstKind.GenericConstraintClause))
		{
			Unsupported(node, "Generic component classes");

			return;
		}

		var component = new ComponentSymbol(Key(node, scope), node, scope);

		if (!Components.TryAdd(component.Name, component))
		{
			Report(node, "HP2003", $"Duplicate component '{node.Value}'.");

			return;
		}

		foreach (var member in
		         node.Children.Where(child =>
			         child.Kind is not (AstKind.Attributes or AstKind.Visibility or AstKind.BaseClass)))
		{
			if (member.Children.Any(child => child is { Kind: AstKind.Modifier, Value: "static", }))
			{
				Unsupported(member, "Static component members");

				continue;
			}

			if (member.Kind == AstKind.Field)
			{
				if (attributes[0] == "Stateless")
				{
					Report(member, "HP2002", "A stateless component cannot have persistent instance fields.");

					continue;
				}

				var typeNode = member.Children.FirstOrDefault(child => child.Kind == AstKind.Type);

				if (!TryType(typeNode, member, out var type))
					continue;

				if (type == PrimitiveType.Void)
				{
					Report(member, "HP2002", "A field cannot have type void.");

					continue;
				}

				if (member.Children.Any(child => child.Kind == AstKind.Attributes))
				{
					Unsupported(member, "Attributes on fields");

					continue;
				}

				var initializer = member.Children[^1] == typeNode ? null : member.Children[^1];
				if (!component.Fields.TryAdd(member.Value!,
					    new(new(component.Fields.Count, member.Value!, type), member, initializer)))
					Report(member, "HP2003", $"Duplicate field '{member.Value}'.");
			}
			else if (member.Kind != AstKind.Function)
				Unsupported(member, $"Component member '{member.Kind.DisplayName()}'");
		}

		var methods = contracts is null
			? declaredMethods.Select(method => (Method: method, Contract: (ClassMethodContract?)null))
			: contracts.Select(contract => (Method: contract.Declaration, Contract: (ClassMethodContract?)contract));

		foreach (var (method, contract) in methods)
		{
			if (method.Children.Any(child => child is { Kind: AstKind.Modifier, Value: "static", }))
				continue;

			if (component.Fields.ContainsKey(method.Value!))
			{
				Report(method, "HP2003", $"Duplicate member '{method.Value}'.");

				continue;
			}

			CollectFunction(method,
				contract is null ? scope : contract.DeclaringType.Scope,
				component,
				contract: contract);
		}
	}
}
