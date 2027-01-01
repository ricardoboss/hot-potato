using HotPotato.Compiler.Ir;
using HotPotato.Compiler.Types;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed partial class FunctionLowerer
{
	private readonly List<(LocalBinding Binding, BoundValue Value, BoundValue Region, bool Mutable)> activeBorrows = [];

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
		var borrow = BorrowValue(node, mutable);
		if (borrow.Value.Type.ListElement is null)
			Fail(node, "HP2002", "A list is required.");

		return borrow;
	}

	private (BoundValue Value, LocalBinding? Binding) BorrowValue(
		AstNode node,
		bool mutable,
		ValueTypeSymbol? context = null)
	{
		if (FindBorrowProjection(node, out var binding, out var region, mutable) is { } view &&
		    binding is not null && region is not null)
		{
			if (!view.Type.IsOwned)
				Fail(node, "HP2002", "An owned value is required.");

			RequireLive(binding, node, region);
			if (mutable && (binding.Immutable || binding.Access == ParameterAccess.Borrow))
				Fail(node,
					"HP2009",
					$"Cannot mutate a read-only {(view.Type.ListElement is null ? "value" : "list")} '{node.Value}'.");

			if (activeBorrows.Any(active =>
				    active.Binding == binding && RegionsOverlap(active.Region, region) && (mutable || active.Mutable)))
				Fail(node, "HP2002", $"Conflicting borrow of '{binding.Name}'.");

			activeBorrows.Add((binding, view, region, mutable));
			binding.Read = true;

			return (view, binding);
		}

		var value = LowerExpression(node, context);
		if (!value.Type.IsOwned)
			Fail(node, "HP2002", "An owned value is required.");

		return (value, null);
	}

	private void EndBorrow((BoundValue Value, LocalBinding? Binding) borrow, AstNode node)
	{
		if (borrow.Binding is not { } binding)
		{
			ReleaseOwnedValue(borrow.Value, node);

			return;
		}

		var index = activeBorrows.FindLastIndex(active =>
			active.Binding == binding && active.Value.Slots.SequenceEqual(borrow.Value.Slots));
		activeBorrows.RemoveAt(index);
	}

	private static bool SymbolicOverlap(string? left, string? right) =>
		left is null || right is null || left.StartsWith(right, StringComparison.Ordinal) ||
		right.StartsWith(left, StringComparison.Ordinal);

	private static bool RegionsOverlap(BoundValue left, BoundValue right) =>
		(left.SymbolicProjection is not null || right.SymbolicProjection is not null ||
		 left.Slots.Count == 0 && left.Type.IsOwned || right.Slots.Count == 0 && right.Type.IsOwned)
			? SymbolicOverlap(left.SymbolicProjection, right.SymbolicProjection)
			: left.Slots.Any(slot => right.Slots.Contains(slot));

	private BoundValue LowerListLength(AstNode node)
	{
		var borrow = BorrowList(node.Children[0], false);
		var target = NewSlot(PrimitiveType.U32);
		Emit(new IrInstruction.ListLength(target,
			borrow.Value.Slots.Single(),
			borrow.Value.Type.ListElement!.Layout,
			node.Span));
		EndBorrow(borrow, node);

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
				node.Children[1]),
			node.Children[1]);
		var target = NewValue(element);
		Emit(new IrInstruction.ListGet(target.Slots,
			borrow.Value.Slots.Single(),
			index,
			element.Layout,
			node.Span));
		EndBorrow(borrow, node);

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
		EndBorrow(borrow, node);

		return null;
	}

	private void RequireLive(LocalBinding binding, AstNode node, BoundValue? view = null)
	{
		var selected = view ?? binding.Value;
		if (binding.Moved || binding.MovedSlots.Overlaps(selected.Slots.Select(slot => slot.Index)) ||
		    binding.MovedProjections.Any(path => SymbolicOverlap(path, selected.SymbolicProjection)))
			Fail(node, "HP2002", $"Value '{binding.Name}' was moved.");
	}

	private void RequireUnborrowed(LocalBinding binding, AstNode node, BoundValue? view = null)
	{
		if (activeBorrows.Any(active => active.Binding == binding &&
		                                RegionsOverlap(active.Region, view ?? binding.Value)))
			Fail(node, "HP2002", $"Value '{binding.Name}' is borrowed.");
	}

	private BoundValue LowerMove(AstNode node, ValueTypeSymbol? context)
	{
		var expression = node.Children.Single();

		if (FindLocalValue(expression, out var binding) is { } view && binding is not null)
		{
			if (!binding.OwnsValue || !view.Type.IsOwned)
				Fail(node, "HP2002", $"Value '{binding.Name}' is not owned.");

			RequireLive(binding, node, view);
			RequireUnborrowed(binding, node, view);
			if (expression.Kind == AstKind.Identifier)
				binding.Moved = true;
			else if (view.SymbolicProjection is { } projection)
				binding.MovedProjections.Add(projection);
			else
				binding.MovedSlots.UnionWith(view.Slots.Select(slot => slot.Index));

			binding.Read = true;

			return view;
		}

		if (expression.Kind == AstKind.IndexAccess && NaturalType(expression.Children[0])?.FixedArray is not null)
			Fail(expression, "HP2002", "Moving an array element requires a statically known index.");

		var value = LowerExpression(expression, context);
		if (!value.Type.IsOwned)
			Fail(node, "HP2002", "move requires an owned value.");

		return value;
	}

	private void ReleaseOwnedValue(BoundValue value, AstNode node, IReadOnlySet<int>? movedSlots = null)
	{
		if (movedSlots is not null && value.Slots.All(slot => movedSlots.Contains(slot.Index)))
			return;

		if (value.Type.ListElement is { } element)
			Emit(new IrInstruction.ReleaseList(value.Slots.Single(), element.Layout, node.Span));
		else if (value.Type.Scalar == PrimitiveType.StringHandle)
			Emit(new IrInstruction.ReleaseString(value.Slots.Single(), node.Span));
		else if (value.Type.Scalar == PrimitiveType.ComponentDescription)
			Emit(new IrInstruction.ReleaseDescription(value.Slots.Single(), node.Span));
		else if (value.Type.FixedArray is { Element.IsOwned: true, Length: { } length, } array)
		{
			for (var index = length - 1; index >= 0; index--)
				ReleaseOwnedValue(ArrayElement(value, array, index), node, movedSlots);
		}
		else if (value.Type.Structure is { } structure)
			foreach (var field in structure.Fields.Values.Reverse().Where(field => field.Type.IsOwned))
				ReleaseOwnedValue(FieldValue(value, field), node, movedSlots);
		else if (value.Type.Enumeration is { IsOwned: true, } enumeration)
		{
			var join = NewBlock();
			var cases = enumeration.Cases.Values.ToList();

			for (var index = 0; index < cases.Count; index++)
			{
				var member = cases[index];
				BlockBuilder? next = null;

				if (index != cases.Count - 1)
				{
					var selected = NewBlock();
					next = NewBlock();
					Terminate(new IrTerminator.Branch(IsCase(value, member, node), selected.Id, next.Id, node.Span));
					current = selected;
				}

				foreach (var field in UnpackEnum(value, member, node).Reverse().Where(field => field.Type.IsOwned))
					ReleaseOwnedValue(field, node);

				Terminate(new IrTerminator.Jump(join.Id, node.Span));
				current = next;
			}

			current = join;
		}
	}

	private void ReleaseOwnedBindings(AstNode node)
	{
		foreach (var scope in scopes)
		foreach (var binding in scope.Values.Reverse())
			if (binding is { OwnsValue: true, Moved: false })
				ReleaseOwnedValue(binding.Value, node, binding.MovedSlots);
	}

	private Dictionary<LocalBinding, OwnershipState> OwnershipSnapshot() =>
		scopes.SelectMany(scope => scope.Values)
			.Where(binding => binding.OwnsValue)
			.ToDictionary(binding => binding,
				binding => new OwnershipState(binding.Moved, new HashSet<int>(binding.MovedSlots),
					new HashSet<string>(binding.MovedProjections, StringComparer.Ordinal)));

	private static void RestoreOwnership(IReadOnlyDictionary<LocalBinding, OwnershipState> snapshot)
	{
		foreach (var (binding, state) in snapshot)
		{
			binding.Moved = state.Moved;
			binding.MovedSlots.Clear();
			binding.MovedSlots.UnionWith(state.MovedSlots);
			binding.MovedProjections.Clear();
			binding.MovedProjections.UnionWith(state.MovedProjections);
		}
	}

	private void RequireEquivalentOwnership(IReadOnlyDictionary<LocalBinding, OwnershipState> expected, AstNode node)
	{
		foreach (var (binding, state) in expected)
			if (binding.Moved != state.Moved || !binding.MovedSlots.SetEquals(state.MovedSlots) ||
			    !binding.MovedProjections.SetEquals(state.MovedProjections))
				Fail(node, "HP2002", $"Control-flow paths leave different ownership states for '{binding.Name}'.");
	}
}
