using HotPotato.Compiler.Ir;
using HotPotato.Compiler.Types;
using HotPotato.Syntax;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed partial class FunctionLowerer
{
	private static bool IsStringLiteral(AstNode node) =>
		node is { Kind: AstKind.Literal, Value: { } text, } && text.StartsWith('"');

	private BoundValue LowerStringLiteral(AstNode node)
	{
		var text = StringLiteral.Decode(node.Value!);
		if (System.Text.Encoding.UTF8.GetByteCount(text) > ushort.MaxValue)
			Fail(node, "HP2002", "String literal exceeds the maximum encoded byte length.");

		var target = NewSlot(PrimitiveType.StringHandle);
		Emit(new IrInstruction.NewString(target, text, node.Span));

		return BoundValue.Scalar(target);
	}

	private BoundValue LowerStringLength(AstNode node)
	{
		var borrow = BorrowValue(node.Children[0], mutable: false);
		var target = NewSlot(PrimitiveType.U32);
		Emit(new IrInstruction.StringByteLength(target, borrow.Value.Slots.Single(), node.Span));
		EndBorrow(borrow, node);

		return BoundValue.Scalar(target);
	}

	private BoundValue LowerStringClone(AstNode node)
	{
		if (node.Children.Skip(1).Any(child => child.Children.Count != 0))
			Fail(node, "HP2005", "String.Clone expects no arguments.");

		var borrow = BorrowValue(node.Children[0].Children[0], mutable: false);
		var target = NewSlot(PrimitiveType.StringHandle);
		Emit(new IrInstruction.CloneString(target, borrow.Value.Slots.Single(), node.Span));
		EndBorrow(borrow, node);

		return BoundValue.Scalar(target);
	}

	private BoundValue LowerStringEquality(AstNode node)
	{
		if (node.Value is not ("==" or "!="))
			Fail(node, "HP2002", "Strings support ordinal equality comparison.");

		if (NaturalType(node.Children[0])?.Scalar != PrimitiveType.StringHandle ||
		    NaturalType(node.Children[1])?.Scalar != PrimitiveType.StringHandle)
			Fail(node, "HP2002", "String equality requires two strings.");

		var left = BorrowValue(node.Children[0], mutable: false);
		var right = BorrowValue(node.Children[1], mutable: false);
		var target = NewSlot(PrimitiveType.Bool);
		Emit(new IrInstruction.StringEqual(target,
			left.Value.Slots.Single(),
			right.Value.Slots.Single(),
			node.Value == "!=",
			node.Span));
		EndBorrow(right, node);
		EndBorrow(left, node);

		return BoundValue.Scalar(target);
	}
}
