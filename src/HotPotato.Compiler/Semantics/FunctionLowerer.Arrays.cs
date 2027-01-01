using HotPotato.Compiler.Ir;
using HotPotato.Compiler.Types;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed partial class FunctionLowerer
{
	private ValueTypeSymbol? InferArrayLiteral(AstNode node)
	{
		ValueTypeSymbol? element = null;
		foreach (var expression in node.Children)
		{
			if (InferenceType(expression) is not { } candidate)
				return null;

			if (element is null || element == candidate)
			{
				element = candidate;

				continue;
			}
			if (element.Scalar is not { } left || candidate.Scalar is not { } right ||
			    PrimitiveTypes.CommonLosslessType(left, right) is not { } common)
				return null;

			element = common;
		}

		return element is not null && declarations.TryFixedArray(element, node.Children.Count, null, node, out var type)
			? type
			: null;
	}

	private BoundValue LowerArrayLiteral(AstNode node, ValueTypeSymbol? context)
	{
		var type = context ?? InferArrayLiteral(node);
		var array = type?.FixedArray;
		if (type is null || array is null)
			Fail(node, "HP2002", "An array literal needs an inferable element type or an explicit fixed array type.");

		if (array.Length is { } length && length != node.Children.Count)
			Fail(node, "HP2002", $"Array literal requires exactly {length} elements.");

		var result = NewValue(type);
		for (var index = 0; index < node.Children.Count; index++)
		{
			var expression = node.Children[index];
			var value = ConvertValue(LowerExpression(expression, array.Element), array.Element, expression);
			if (result.Slots.Count != 0)
				CopyValue(ArrayElement(result, array, index), value, expression);
		}

		return result;
	}

	private BoundValue LowerArrayLength(AstNode node)
	{
		var operand = node.Children.Single();
		var type = NaturalType(operand)!;
		if (type.IsOwned)
			EndBorrow(BorrowValue(operand, mutable: false), node);
		else
			_ = LowerExpression(operand);

		return BoundValue.Scalar(type.FixedArray!.Length is { } length
			? EmitConstant(PrimitiveType.U32, length, node)
			: NewSlot(PrimitiveType.U32));
	}

	private BoundValue ArrayElement(BoundValue value, FixedArrayTypeSymbol array, int index) =>
		value.Slots.Count == 0
			? NewValue(array.Element) with { SymbolicProjection = $"{value.SymbolicProjection}i:{index}/", }
			: new(array.Element, [.. value.Slots.Skip(index * array.Element.Layout.Count).Take(array.Element.Layout.Count)]);

	private bool TryStaticIndex(AstNode node, out int index)
	{
		index = 0;
		if (node is { Kind: AstKind.Identifier, Value: { } name, } &&
		    function.GenericConstants?.TryGetValue(name, out var constant) == true &&
		    constant.Value is { } number && constant.Type.CanConvertImplicitlyTo(PrimitiveType.U32) &&
		    number >= 0 && number <= int.MaxValue)
		{
			index = (int)number;

			return true;
		}
		if (node.Kind != AstKind.Literal || !IntegerValue.TryParse(node.Value ?? "", out var literal) ||
		    literal < 0 || literal > int.MaxValue)
			return false;

		if (node.Children is [var declared] &&
		    (TypeOf(declared).Scalar is not { } scalar || !scalar.CanConvertImplicitlyTo(PrimitiveType.U32) ||
		     !scalar.Fits(literal)))
			return false;

		index = (int)literal;

		return true;
	}

	private BoundValue? FindBorrowProjection(AstNode node, out LocalBinding? binding,
		out BoundValue? region, bool write = false)
	{
		if (FindLocalValue(node, out binding, write) is { } direct)
		{
			region = direct;

			return direct;
		}
		if (node.Kind is AstKind.MemberAccess or AstKind.IndexAccess &&
		    FindBorrowProjection(node.Children[0], out binding, out region, write) is { } parent && binding is not null)
		{
			if (node.Kind == AstKind.MemberAccess && parent.Type.Structure is not null)
				return SelectStructField(parent, node, write);

			if (node.Kind == AstKind.IndexAccess && parent.Type.FixedArray is not null)
				return LowerArrayIndex(node, parent, borrow: true);
		}
		binding = null;
		region = null;

		return null;
	}

	private BoundValue LowerArrayIndex(AstNode node, BoundValue? receiver = null,
		List<IrInstruction.IndexedCopy>? writebacks = null, bool borrow = false)
	{
		var value = receiver ?? LowerExpression(node.Children[0]);
		var array = value.Type.FixedArray;
		if (array is null)
			Fail(node, "HP2002", "A fixed array is required.");

		if (array.Element.IsOwned && !borrow && writebacks is null)
			Fail(node, "HP2002", "An owned array element must be moved or borrowed.");

		var indexNode = node.Children[1];
		var index = Convert(Scalar(LowerExpression(indexNode, PrimitiveType.U32), indexNode),
			PrimitiveType.U32, indexNode);
		if (known.TryGetValue(index.Index, out var constant))
		{
			if (constant < 0 || constant >= ushort.MaxValue || array.Length is { } length && constant >= length)
				Fail(indexNode, "HP2010", "Fixed array index is out of bounds.");

			if (array.Length is not null || function.IsGenericDefinition)
				return ArrayElement(value, array, (int)constant);
		}

		if (array.Element.IsOwned && writebacks is not null)
			Fail(node, "HP2002", "Replacing an owned array element requires a statically known index.");

		var result = NewValue(array.Element);
		if (function.IsGenericDefinition)
			return result;

		if (array.Length is not > 0)
			Fail(node, "HP2002", "An empty array cannot be indexed.");

		if (result.Slots.Count == 0)
			Unsupported(node, "Variable indexing of zero-width array elements");

		var captured = NewSlot(PrimitiveType.U32);
		Emit(new IrInstruction.Copy(captured, index, indexNode.Span));
		var operation = new IrInstruction.IndexedCopy(value.Slots[0], result.Slots[0], captured,
			array.Length.Value, result.Slots.Count, borrow && array.Element.IsOwned ? IndexedAccess.Borrow : IndexedAccess.Read,
			node.Span);
		Emit(operation);
		writebacks?.Add(operation with { Access = IndexedAccess.Store, });

		return result;
	}
}
