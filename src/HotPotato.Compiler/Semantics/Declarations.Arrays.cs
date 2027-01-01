using HotPotato.Compiler.Types;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed partial class Declarations
{
	private readonly Dictionary<(ValueTypeSymbol Element, int? Length, string? Symbol), FixedArrayTypeSymbol> arrays = [];

	private bool TryArrayType(
		AstNode node,
		SourceScope? scope,
		IReadOnlyDictionary<string, ValueTypeSymbol>? substitutions,
		IReadOnlyDictionary<string, GenericConstantArgument>? constants,
		out ValueTypeSymbol type)
	{
		type = PrimitiveType.Void;
		if (node.Children is not [var elementNode, var lengthNode] ||
		    !TryValueType(elementNode, node, out var element, scope, substitutions: substitutions, constants: constants))
			return false;

		if (lengthNode is { Kind: AstKind.Identifier, Value: { } parameter, } &&
		    constants?.TryGetValue(parameter, out var constant) == true)
		{
			if (constant.Value is not { } length)
				return TryFixedArray(element, null, constant.Symbol ?? parameter, node, out type);

			if (length >= 0 && length <= ushort.MaxValue)
				return TryFixedArray(element, (int)length, null, node, out type);
		}
		else if (lengthNode.Kind == AstKind.Literal && IntegerValue.TryParse(lengthNode.Value ?? "", out var literal) &&
		         literal >= 0 && literal <= ushort.MaxValue)
			return TryFixedArray(element, (int)literal, null, node, out type);

		Report(lengthNode, "HP2002", "An inline array length currently requires a nonnegative integer literal or const parameter within the slot limit.");

		return false;
	}

	public bool TryFixedArray(ValueTypeSymbol element, int? length, string? symbol, AstNode use, out ValueTypeSymbol type)
	{
		type = PrimitiveType.Void;
		if (element.IsVoid ||
		    element.Layout.Any(word => word is PrimitiveType.ComponentDescription or PrimitiveType.TimerTick or
		                              PrimitiveType.TimerCallback))
		{
			Report(use, "HP2002", "Fixed arrays require ordinary non-void elements.");

			return false;
		}
		if (length is < 0 or > ushort.MaxValue || (long)(length ?? 0) * element.Layout.Count > ushort.MaxValue)
		{
			Report(use, "HP2002", "Fixed array layout exceeds the slot limit.");

			return false;
		}
		var key = (element, length, symbol);
		if (!arrays.TryGetValue(key, out var array))
		{
			array = new(element, length, symbol);
			arrays.Add(key, array);
		}
		type = new(null, null, FixedArray: array);

		return true;
	}
}
