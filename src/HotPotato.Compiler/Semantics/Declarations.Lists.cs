using HotPotato.Compiler.Types;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed partial class Declarations
{
	public bool IsListType(AstNode? node, SourceScope? scope)
	{
		if (node is not { Kind: AstKind.Type, Value: { } name, })
			return false;

		if (IsSdkType(name, "Core.List", scope))
			return true;

		return name == "List" && sdkTypes.Contains("Core.List") && FindClasses(name, scope).Length == 0;
	}

	private bool TryListType(
		AstNode node,
		SourceScope? scope,
		IReadOnlyDictionary<string, ValueTypeSymbol>? substitutions,
		out ValueTypeSymbol type)
	{
		type = PrimitiveType.Void;

		if (node.Children is not [{ Kind: AstKind.GenericArguments, Children: [var elementNode], }])
		{
			Report(node, "HP2005", "List requires exactly one element type.");

			return false;
		}

		if (!TryValueType(elementNode,
			    node,
			    out var element,
			    scope,
			    allowDescription: true,
			    substitutions: substitutions))
			return false;

		if (element.Layout.Count == 0 ||
		    element.Layout.Any(word =>
			    !word.IsInteger() && word is not (PrimitiveType.Bool or PrimitiveType.ComponentDescription)))
		{
			Report(node, "HP2001", "Lists of owned values or resource handles are not implemented yet.");

			return false;
		}

		type = new(PrimitiveType.ListHandle, null, ListElement: element);

		return true;
	}
}
