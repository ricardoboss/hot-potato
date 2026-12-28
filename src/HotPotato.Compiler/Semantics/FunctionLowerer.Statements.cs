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
		var typeNode = node.Children.FirstOrDefault(child => child.Kind == AstKind.Type);
		if (typeNode is null)
			Unsupported(node, "Local type");

		var initializer = node.Children.Last();
		if (initializer == typeNode || initializer.Kind == AstKind.Modifier)
			Unsupported(node, "Local variables without an initializer");

		var declared = typeNode.Value == "var" ? (PrimitiveType?)null : TypeOf(typeNode);
		if (declared == PrimitiveType.Void)
			Fail(typeNode, "HP2002", "A local cannot have type void.");

		var value = LowerExpression(initializer, declared);
		if (declared is { } target)
			value = Convert(value, target, initializer);

		var local = NewSlot(value.Type, node.Value);
		Declare(new(local, node, node.Children.Any(child => child is { Kind: AstKind.Modifier, Value: "const", })),
			node);
		Emit(new IrInstruction.Copy(local, value, node.Span));
	}

	private void LowerAssignment(AstNode node)
	{
		var left = node.Children[0];
		var right = node.Children[1];

		if (left.Kind == AstKind.Discard && node.Value == "=")
		{
			_ = LowerExpression(right);

			return;
		}

		if (left.Kind == AstKind.Identifier && Find(left.Value) is null && FindField(left.Value) is { } field)
		{
			if (node.Value != "=")
				Unsupported(node, $"Assignment operator '{node.Value}'");
			var assigned = Convert(LowerExpression(right, field.Field.Type), field.Field.Type, right);
			Emit(new IrInstruction.StoreField(field.Field, assigned, node.Span));

			return;
		}

		var local = MutableLocal(left);
		if (node.Value != "=")
			Unsupported(node, $"Assignment operator '{node.Value}'");

		var value = Convert(LowerExpression(right, local.Slot.Type), local.Slot.Type, right);
		Emit(new IrInstruction.Copy(local.Slot, value, node.Span));
	}

	private void LowerIncrement(AstNode node)
	{
		var target = node.Children.Single();

		if (target.Kind == AstKind.Identifier && Find(target.Value) is null && FindField(target.Value) is { } field)
		{
			if (!field.Field.Type.IsInteger())
				Fail(node, "HP2002", "Increment and decrement require integer storage.");
			var original = LowerIdentifier(target);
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

		var local = MutableLocal(target);
		if (!local.Slot.Type.IsInteger())
			Fail(node, "HP2002", "Increment and decrement require integer storage.");

		local.Read = true;
		var one = EmitConstant(local.Slot.Type, 1, node);
		var op = node.Value == "++" ? BinaryOperator.Add : BinaryOperator.Subtract;
		var value = NewSlot(local.Slot.Type);
		Emit(new IrInstruction.Binary(value, op, local.Slot, one, node.Span));
		Emit(new IrInstruction.Copy(local.Slot, value, node.Span));
	}

	private LocalBinding MutableLocal(AstNode node)
	{
		if (node.Kind != AstKind.Identifier)
			Unsupported(node, "Assignment target");

		var local = Find(node.Value);
		if (local is null)
			Fail(node, "HP2004", $"Unknown local '{node.Value}'.");

		if (local.Immutable)
			Fail(node, "HP2009", $"Cannot modify constant local '{node.Value}'.");

		return local;
	}

	private void LowerReturn(AstNode node)
	{
		if (function.ReturnType == PrimitiveType.Void)
		{
			if (node.Children.Count != 0)
				Fail(node, "HP2002", "A void function cannot return a value.");

			Terminate(new IrTerminator.Return([], node.Span));

			return;
		}

		if (node.Children.Count != 1)
			Fail(node, "HP2006", "A return value is required.");

		var expression = node.Children[0];
		var value = Convert(LowerExpression(expression, function.ReturnType), function.ReturnType, expression);
		Terminate(new IrTerminator.Return([value], node.Span));
	}

	private void LowerIf(AstNode node)
	{
		var condition = Convert(LowerExpression(node.Children[0], PrimitiveType.Bool),
			PrimitiveType.Bool,
			node.Children[0]);
		var whenTrue = NewBlock();
		var whenFalse = NewBlock();
		Terminate(new IrTerminator.Branch(condition, whenTrue.Id, whenFalse.Id, node.Span));

		current = whenTrue;
		LowerScopedStatement(node.Children[1]);
		var trueEnd = current;

		current = whenFalse;
		if (node.Children.Count > 2)
			LowerScopedStatement(node.Children[2]);
		var falseEnd = current;

		if (trueEnd is null && falseEnd is null)
			return;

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

		current = check;
		var conditionNode = node.Children[1].Children.SingleOrDefault();
		var condition = conditionNode is null
			? EmitConstant(PrimitiveType.Bool, 1, node)
			: Convert(LowerExpression(conditionNode, PrimitiveType.Bool), PrimitiveType.Bool, conditionNode);
		Terminate(new IrTerminator.Branch(condition, body.Id, exit.Id, node.Span));

		current = body;
		LowerScopedStatement(node.Children[3]);

		if (current is not null)
		{
			var update = node.Children[2].Children.SingleOrDefault();
			if (update is not null)
				LowerStatement(update);

			Terminate(new IrTerminator.Jump(check.Id, node.Span));
		}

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
