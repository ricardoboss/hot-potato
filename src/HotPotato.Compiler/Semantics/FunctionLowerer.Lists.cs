using HotPotato.Compiler.Ir;
using HotPotato.Compiler.Types;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed partial class FunctionLowerer
{
	private readonly Dictionary<LocalBinding, (int Readers, bool Mutable)> activeBorrows = [];

	private BoundValue LowerListConstruction(AstNode node)
	{
		var type = TypeOf(node.Children[0]);
		if (node.Children.Skip(1).Any(child => child.Children.Count != 0))
			Unsupported(node, "List constructor arguments");

		return NewList(type, node);
	}

	private BoundValue NewList(ValueTypeSymbol type, AstNode node)
	{
		var list = NewValue(type);
		Emit(new IrInstruction.NewList(list.Slots.Single(), type.ListElement!.Layout, node.Span));

		return list;
	}

	private BoundValue LowerListLiteral(AstNode node, ValueTypeSymbol type)
	{
		var list = NewList(type, node);
		var element = type.ListElement!;
		foreach (var expression in node.Children)
		{
			var value = ConvertValue(LowerExpression(expression, element), element, expression);
			Emit(new IrInstruction.AppendList(list.Slots.Single(), value.Slots, element.Layout, expression.Span));
		}

		return list;
	}

	private (BoundValue Value, LocalBinding? Binding) BorrowList(AstNode node, bool mutable)
	{
		if (node.Kind == AstKind.Identifier && Find(node.Value) is { } binding)
		{
			if (binding.Value.Type.ListElement is null)
				Fail(node, "HP2002", "A list is required.");

			RequireLive(binding, node);

			if (mutable && (binding.Immutable || binding.Access == ParameterAccess.Borrow))
				Fail(node, "HP2009", $"Cannot mutate a read-only list '{binding.Name}'.");

			var active = activeBorrows.GetValueOrDefault(binding);
			if (active.Mutable || (mutable && active.Readers != 0))
				Fail(node, "HP2002", $"Conflicting borrow of '{binding.Name}'.");

			activeBorrows[binding] = mutable ? (0, true) : (active.Readers + 1, false);
			binding.Read = true;

			return (binding.Value, binding);
		}

		var value = LowerExpression(node);
		if (value.Type.ListElement is null)
			Fail(node, "HP2002", "A list is required.");

		return (value, null);
	}

	private void EndListBorrow((BoundValue Value, LocalBinding? Binding) borrow, AstNode node)
	{
		if (borrow.Binding is not { } binding)
		{
			ReleaseOwnedValue(borrow.Value, node);

			return;
		}

		var active = activeBorrows[binding];
		if (active.Mutable || active.Readers == 1)
			_ = activeBorrows.Remove(binding);
		else
			activeBorrows[binding] = (active.Readers - 1, false);
	}

	private BoundValue LowerListLength(AstNode node)
	{
		var borrow = BorrowList(node.Children[0], false);
		var target = NewSlot(PrimitiveType.U32);
		Emit(new IrInstruction.ListLength(target,
			borrow.Value.Slots.Single(),
			borrow.Value.Type.ListElement!.Layout,
			node.Span));
		EndListBorrow(borrow, node);

		return BoundValue.Scalar(target);
	}

	private BoundValue LowerListIndex(AstNode node)
	{
		var borrow = BorrowList(node.Children[0], false);
		var element = borrow.Value.Type.ListElement!;
		if (element.IsOwned)
			Fail(node, "HP2002", "Owned list elements cannot be copied by indexing.");

		var index = Scalar(ConvertValue(LowerExpression(node.Children[1], PrimitiveType.U32),
			PrimitiveType.U32,
			node.Children[1]), node.Children[1]);
		var target = NewValue(element);
		Emit(new IrInstruction.ListGet(target.Slots,
			borrow.Value.Slots.Single(),
			index,
			element.Layout,
			node.Span));
		EndListBorrow(borrow, node);

		return target;
	}

	private BoundValue? LowerListCall(AstNode node)
	{
		var callee = node.Children[0];
		if (callee.Value != "Add")
			Unsupported(callee, $"List method '{callee.Value}'");

		var arguments = node.Children.FirstOrDefault(child => child.Kind == AstKind.ArgumentList)?.Children ?? [];
		if (arguments is not [{ Value: null, Children.Count: 1, }])
			Fail(node, "HP2005", "List.Add requires one positional argument.");

		var expression = arguments[0].Children[0];
		var borrow = BorrowList(callee.Children[0], true);
		var element = borrow.Value.Type.ListElement!;
		var value = ConvertValue(LowerExpression(expression, element), element, expression);
		Emit(new IrInstruction.AppendList(borrow.Value.Slots.Single(), value.Slots, element.Layout, node.Span));
		EndListBorrow(borrow, node);

		return null;
	}

	private void RequireLive(LocalBinding binding, AstNode node)
	{
		if (binding.Moved)
			Fail(node, "HP2002", $"Value '{binding.Name}' was moved.");
	}

	private void RequireUnborrowed(LocalBinding binding, AstNode node)
	{
		if (activeBorrows.ContainsKey(binding))
			Fail(node, "HP2002", $"Value '{binding.Name}' is borrowed.");
	}

	private BoundValue LowerMove(AstNode node, ValueTypeSymbol? context)
	{
		var expression = node.Children.Single();
		if (expression.Kind == AstKind.Identifier && Find(expression.Value) is { } binding)
		{
			if (!binding.OwnsValue)
				Fail(node, "HP2002", $"Value '{binding.Name}' is not owned.");

			RequireLive(binding, node);
			RequireUnborrowed(binding, node);
			binding.Moved = true;
			binding.Read = true;

			return binding.Value;
		}

		var value = LowerExpression(expression, context);
		if (!value.Type.IsOwned)
			Fail(node, "HP2002", "move requires an owned value.");

		return value;
	}

	private void ReleaseOwnedValue(BoundValue value, AstNode node)
	{
		if (value.Type.ListElement is { } element)
			Emit(new IrInstruction.ReleaseList(value.Slots.Single(), element.Layout, node.Span));
		else if (value.Type.Scalar == PrimitiveType.ComponentDescription)
			Emit(new IrInstruction.ReleaseDescription(value.Slots.Single(), node.Span));
	}

	private void ReleaseOwnedBindings(AstNode node)
	{
		foreach (var scope in scopes)
		foreach (var binding in scope.Values.Reverse())
			if (binding.OwnsValue && !binding.Moved)
				ReleaseOwnedValue(binding.Value, node);
	}

	private Dictionary<LocalBinding, bool> OwnershipSnapshot() =>
		scopes.SelectMany(scope => scope.Values)
			.Where(binding => binding.OwnsValue)
			.ToDictionary(binding => binding, binding => binding.Moved);

	private static void RestoreOwnership(IReadOnlyDictionary<LocalBinding, bool> snapshot)
	{
		foreach (var (binding, moved) in snapshot)
			binding.Moved = moved;
	}

	private void RequireEquivalentOwnership(IReadOnlyDictionary<LocalBinding, bool> expected, AstNode node)
	{
		foreach (var (binding, moved) in expected)
			if (binding.Moved != moved)
				Fail(node, "HP2002", $"Control-flow paths leave different ownership states for '{binding.Name}'.");
	}
}
