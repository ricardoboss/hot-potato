using HotPotato.Compiler.Ir;
using HotPotato.Compiler.Types;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed partial class FunctionLowerer
{
	private void LowerStatement(AstNode node)
	{
		if (current is null)
			Unsupported(node, "Unreachable statements");

		switch (node.Kind)
		{
			case AstKind.Block:
				EnterScope();
				foreach (var child in node.Children)
					LowerStatement(child);
				LeaveScope();

				break;
			case AstKind.Variable:
				LowerVariable(node);

				break;
			case AstKind.Assignment:
				LowerAssignment(node);

				break;
			case AstKind.Increment:
				LowerIncrement(node);

				break;
			case AstKind.ExpressionStatement:
				LowerStatement(node.Children.Single());

				break;
			case AstKind.Call:
				var result = LowerCall(node);
				if (result is not null)
					Fail(node, "HP2008", "A non-void result must be used or explicitly discarded.");

				break;
			case AstKind.Unary when node.Value == "try":
				if (!LowerTry(node).Type.IsVoid)
					Fail(node, "HP2008", "A non-void result must be used or explicitly discarded.");

				break;
			case AstKind.Identifier or AstKind.MemberAccess or AstKind.IndexAccess or AstKind.Literal:
			case AstKind.Binary or AstKind.Cast:
				Fail(node, "HP2008", "A value expression is not a valid statement. Use or explicitly discard the value.");

				break;
			case AstKind.DoMatch or AstKind.Match or AstKind.IfExpression:
				_ = LowerExpression(node, PrimitiveType.Void);

				break;
			case AstKind.Yield:
				LowerYield(node);

				break;
			case AstKind.Return:
				LowerReturn(node);

				break;
			case AstKind.If:
				LowerIf(node);

				break;
			case AstKind.For:
				LowerFor(node);

				break;
			default:
				Unsupported(node, $"Statement '{node.Kind.DisplayName()}'");

				break;
		}
	}

	private void LowerVariable(AstNode node)
	{
		var typeNode = node.Children.FirstOrDefault(child => child.Kind is AstKind.Type or AstKind.ArrayType);
		if (typeNode is null)
			Unsupported(node, "Local type");

		var initializer = node.Children.Last();
		var declared = typeNode.Value == "var" ? null : TypeOf(typeNode);
		if (declared?.IsVoid == true)
			Fail(typeNode, "HP2002", "A local cannot have type void.");

		BoundValue value;
		if (initializer == typeNode || initializer.Kind == AstKind.Modifier)
		{
			if (declared is not { FixedArray: not null, IsDefaultable: true, })
				Unsupported(node, "Local variables without an initializer");

			value = new(declared, [.. declared.Layout.Select(word => EmitConstant(word, 0, node))]);
		}
		else
			value = LowerExpression(initializer, declared);

		if (value.Type.IsVoid)
			Fail(initializer, "HP2002", "A local cannot have type void.");

		if (declared is { } target)
			value = ConvertValue(value, target, initializer);

		var local = NewValue(value.Type, node.Value);
		Declare(new(node.Value!,
				local,
				node,
				node.Children.Any(child => child is { Kind: AstKind.Modifier, Value: "const", })),
			node);
		CopyValue(local, value, node);
	}

	private void LowerAssignment(AstNode node)
	{
		var left = node.Children[0];
		var right = node.Children[1];

		if (FindConstructorProperty(left) is { } property)
		{
			if (node.Value != "=")
				Unsupported(node, $"Assignment operator '{node.Value}'");

			var assigned = ConvertValue(LowerExpression(right, property.Type), property.Type, right);
			WriteConstructorProperty(property, assigned, node);
			return;
		}

		if (FindConfiguration(left) is not null || FindDescriptionProperty(left) is not null)
			Fail(left, "HP2002", "Component configuration is read-only after construction.");

		if (left.Kind == AstKind.Discard && node.Value == "=")
		{
			ReleaseOwnedValue(LowerExpression(right), right);

			return;
		}

		if (left.Kind == AstKind.Identifier && Find(left.Value) is null && FindField(left.Value) is { } field)
		{
			RequireWritableStateField(field, left);
			if (node.Value != "=")
				Unsupported(node, $"Assignment operator '{node.Value}'");

			var assigned = Convert(Scalar(LowerExpression(right, field.Field.Type), right), field.Field.Type, right);
			Emit(new IrInstruction.StoreField(field.Field, assigned, node.Span));

			return;
		}

		List<IrInstruction.IndexedCopy> writebacks = [];
		var local = MutableTarget(left, writebacks);
		if (node.Value != "=")
			Unsupported(node, $"Assignment operator '{node.Value}'");

		_ = FindLocalValue(left, out var binding, write: true);
		if (local.Type.IsOwned && binding is not { OwnsValue: true, })
			Fail(left, "HP2002", "A borrowed value cannot be reassigned.");

		if (binding?.Value.Type.IsOwned == true)
		{
			if (binding.Moved && left.Kind != AstKind.Identifier)
				Fail(left, "HP2002", "A moved owner must be reinitialized before its members can be assigned.");

			if (local.SymbolicProjection is { } projection &&
			    binding.MovedProjections.Any(path => projection != path && projection.StartsWith(path, StringComparison.Ordinal)))
				Fail(left, "HP2002", "A moved element must be reinitialized before assigning its members.");

			RequireUnborrowed(binding, left, local);
		}

		var value = ConvertValue(LowerExpression(right, local.Type), local.Type, right);
		if (local.Type.IsOwned)
		{
			if (!binding!.Moved)
				ReleaseOwnedValue(local, left, binding.MovedSlots);

			if (left.Kind == AstKind.Identifier)
			{
				binding.Moved = false;
				binding.MovedSlots.Clear();
				binding.MovedProjections.Clear();
			}
			else if (local.SymbolicProjection is { } projection)
				binding.MovedProjections.RemoveWhere(path => path.StartsWith(projection, StringComparison.Ordinal));
			else
				binding.MovedSlots.ExceptWith(local.Slots.Select(slot => slot.Index));
		}

		CopyValue(local, value, node);
		foreach (var writeback in writebacks.AsEnumerable().Reverse())
			Emit(writeback);
	}

	private void LowerIncrement(AstNode node)
	{
		var target = node.Children.Single();

		if (target.Kind == AstKind.Identifier && Find(target.Value) is null && FindField(target.Value) is { } field)
		{
			RequireWritableStateField(field, target);
			if (!field.Field.Type.IsInteger())
				Fail(node, "HP2002", "Increment and decrement require integer storage.");
			var original = Scalar(LowerIdentifier(target), target);
			var delta = EmitConstant(field.Field.Type, 1, node);
			var updated = NewSlot(field.Field.Type);
			Emit(new IrInstruction.Binary(updated,
				node.Value == "++" ? BinaryOperator.Add : BinaryOperator.Subtract,
				original,
				delta,
				node.Span));
			Emit(new IrInstruction.StoreField(field.Field, updated, node.Span));

			return;
		}

		List<IrInstruction.IndexedCopy> writebacks = [];
		var localValue = MutableTarget(target, writebacks, read: true);
		if (FindLocalValue(target, out var owner, write: true) is { } view && owner?.Value.Type.IsOwned == true)
		{
			RequireLive(owner, target, view);
			RequireUnborrowed(owner, target, view);
		}
		var local = Scalar(localValue, target);
		if (!local.Type.IsInteger())
			Fail(node, "HP2002", "Increment and decrement require integer storage.");

		var one = EmitConstant(local.Type, 1, node);
		var op = node.Value == "++" ? BinaryOperator.Add : BinaryOperator.Subtract;
		var value = NewSlot(local.Type);
		Emit(new IrInstruction.Binary(value, op, local, one, node.Span));
		Emit(new IrInstruction.Copy(local, value, node.Span));
		foreach (var writeback in writebacks.AsEnumerable().Reverse())
			Emit(writeback);
	}

	private void RequireWritableStateField(ComponentFieldSymbol field, AstNode node)
	{
		if (!field.Writable)
			Fail(node, "HP2002", $"Property '{field.Field.Name}' is read-only.");
	}

	private BoundValue MutableTarget(AstNode node, List<IrInstruction.IndexedCopy> writebacks, bool read = false)
	{
		if (node.Kind == AstKind.MemberAccess)
			return SelectStructField(MutableTarget(node.Children[0], writebacks, read), node, write: true);

		if (node.Kind == AstKind.IndexAccess && NaturalType(node.Children[0])?.FixedArray is not null)
			return LowerArrayIndex(node, MutableTarget(node.Children[0], writebacks, read: true), writebacks);


		if (node.Kind != AstKind.Identifier)
			Unsupported(node, "Assignment target");

		var local = Find(node.Value);
		if (local is null)
			Fail(node, "HP2004", $"Unknown local '{node.Value}'.");

		if (local.Immutable)
			Fail(node, "HP2009", $"Cannot modify constant local '{node.Value}'.");

		local.Read |= read;

		return local.Value;
	}

	private void LowerReturn(AstNode node)
	{
		if (expressionTargets.Count != 0 && temporaryGuard != 0)
			Unsupported(node, "Returning through a partially evaluated expression");
		if (function.ConfigurationConstructor is not null)
		{
			if (node.Children.Count != 0)
				Fail(node, "HP2002", "A constructor cannot return a value.");

			FinishConstructor(node);
			return;
		}

		if (function.ReturnType.IsVoid)
		{
			if (node.Children.Count != 0)
				Fail(node, "HP2002", "A void function cannot return a value.");

			ReleaseOwnedBindings(node);
			Terminate(new IrTerminator.Return([], node.Span));

			return;
		}

		if (node.Children.Count != 1)
			Fail(node, "HP2006", "A return value is required.");

		var expression = node.Children[0];
		var value = ConvertValue(LowerExpression(expression, function.ReturnType), function.ReturnType, expression);
		ReleaseOwnedBindings(node);
		Terminate(new IrTerminator.Return(value.Slots, node.Span));
	}

	private void LowerIf(AstNode node)
	{
		var condition = Convert(Scalar(LowerExpression(node.Children[0], PrimitiveType.Bool), node.Children[0]),
			PrimitiveType.Bool,
			node.Children[0]);
		var whenTrue = NewBlock();
		var whenFalse = NewBlock();
		Terminate(new IrTerminator.Branch(condition, whenTrue.Id, whenFalse.Id, node.Span));

		var before = OwnershipSnapshot();
		var beforeConfiguration = ConfigurationSnapshot();
		current = whenTrue;
		LowerScopedStatement(node.Children[1]);
		var trueEnd = current;
		var trueOwnership = OwnershipSnapshot();
		var trueConfiguration = ConfigurationSnapshot();

		RestoreOwnership(before);
		RestoreConfiguration(beforeConfiguration);
		current = whenFalse;
		if (node.Children.Count > 2)
			LowerScopedStatement(node.Children[2]);
		var falseEnd = current;

		if (trueEnd is null && falseEnd is null)
			return;

		if (trueEnd is not null && falseEnd is not null)
		{
			RequireEquivalentOwnership(trueOwnership, node);
			initializedConfiguration.IntersectWith(trueConfiguration);
		}
		else if (trueEnd is not null)
		{
			RestoreOwnership(trueOwnership);
			RestoreConfiguration(trueConfiguration);
		}

		var join = NewBlock();
		if (trueEnd is not null)
			trueEnd.Terminator = new IrTerminator.Jump(join.Id, node.Span);
		if (falseEnd is not null)
			falseEnd.Terminator = new IrTerminator.Jump(join.Id, node.Span);

		current = join;
	}

	private void LowerFor(AstNode node)
	{
		EnterScope();
		var initializer = node.Children[0].Children.SingleOrDefault();
		if (initializer is not null)
			LowerStatement(initializer);

		var check = NewBlock();
		var body = NewBlock();
		var exit = NewBlock();
		Terminate(new IrTerminator.Jump(check.Id, node.Span));

		var beforeLoop = OwnershipSnapshot();
		var loopConfiguration = ConfigurationSnapshot();
		current = check;
		var conditionNode = node.Children[1].Children.SingleOrDefault();
		var condition = conditionNode is null
			? EmitConstant(PrimitiveType.Bool, 1, node)
			: Convert(Scalar(LowerExpression(conditionNode, PrimitiveType.Bool), conditionNode),
				PrimitiveType.Bool,
				conditionNode);
		RequireEquivalentOwnership(beforeLoop, node);
		Terminate(new IrTerminator.Branch(condition, body.Id, exit.Id, node.Span));

		current = body;
		LowerScopedStatement(node.Children[3]);

		if (current is not null)
		{
			var update = node.Children[2].Children.SingleOrDefault();
			if (update is not null)
				LowerStatement(update);

			RequireEquivalentOwnership(beforeLoop, node);
			Terminate(new IrTerminator.Jump(check.Id, node.Span));
		}

		RestoreOwnership(beforeLoop);
		RestoreConfiguration(loopConfiguration);
		current = exit;
		LeaveScope();
	}

	private void LowerScopedStatement(AstNode node)
	{
		EnterScope();
		LowerStatement(node);
		LeaveScope();
	}
}
