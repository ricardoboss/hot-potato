using System.Numerics;
using HotPotato.Compiler.Ir;
using HotPotato.Compiler.Types;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed partial class FunctionLowerer
{
	private readonly Dictionary<int, BigInteger> known = [];

	private IrSlot LowerExpression(AstNode node, PrimitiveType? context = null)
	{
		switch (node.Kind)
		{
			case AstKind.Literal:
				return LowerLiteral(node, context);
			case AstKind.Identifier:
				return LowerIdentifier(node);
			case AstKind.Binary:
				return LowerBinary(node, context);
			case AstKind.Unary:
				return LowerUnary(node, context);
			case AstKind.Cast:
				if (!PrimitiveTypes.TryParse(node.Value, out var type) || !type.IsInteger())
					Unsupported(node, $"Cast to '{node.Value}'");

				return Convert(LowerExpression(node.Children.Single()), type, node, explicitCast: true);
			case AstKind.Call:
				var result = LowerCall(node);
				if (result is null)
					Fail(node, "HP2002", "A void call cannot produce a value.");

				return result;
			default:
				Unsupported(node, $"Expression '{node.Kind.DisplayName()}'");
				return null!;
		}
	}

	private IrSlot LowerLiteral(AstNode node, PrimitiveType? context)
	{
		if (node.Value is "true" or "false")
			return EmitConstant(PrimitiveType.Bool, node.Value == "true" ? 1 : 0, node);

		if (!IntegerValue.TryParse(node.Value ?? "", out var value))
			Unsupported(node, $"Literal '{node.Value}'");

		var literalType = node.Children.Count == 0
			? context is { } expected && expected.IsInteger() ? expected : PrimitiveType.I32
			: TypeOf(node.Children.Single());

		return EmitConstant(literalType, value, node);
	}

	private IrSlot LowerIdentifier(AstNode node)
	{
		var binding = Find(node.Value);
		if (binding is not null)
		{
			binding.Read = true;

			return binding.Slot;
		}

		if (declarations.Globals.TryGetValue(node.Value!, out var global))
		{
			var target = NewSlot(global.Type);
			Emit(new IrInstruction.LoadGlobal(target, global.Name, node.Span));

			return target;
		}

		Fail(node, "HP2004", $"Unknown identifier '{node.Value}'.");

		return null!;
	}

	private IrSlot LowerBinary(AstNode node, PrimitiveType? context)
	{
		var op = node.Value switch
		{
			"+" => BinaryOperator.Add,
			"-" => BinaryOperator.Subtract,
			"*" => BinaryOperator.Multiply,
			"/" => BinaryOperator.Divide,
			"%" => BinaryOperator.Remainder,
			"==" => BinaryOperator.Equal,
			"!=" => BinaryOperator.NotEqual,
			"<" => BinaryOperator.Less,
			"<=" => BinaryOperator.LessOrEqual,
			">" => BinaryOperator.Greater,
			">=" => BinaryOperator.GreaterOrEqual,
			_ => (BinaryOperator?)null,
		};
		if (op is null)
			Unsupported(node, $"Operator '{node.Value}'");

		var leftNode = node.Children[0];
		var rightNode = node.Children[1];
		var left = LowerExpression(leftNode, NaturalType(rightNode) ?? context);
		var right = LowerExpression(rightNode, left.Type);

		return EmitBinary(op.Value, left, right, node);
	}

	private IrSlot LowerUnary(AstNode node, PrimitiveType? context)
	{
		var child = node.Children.Single();
		if (node.Value == "-" && child.Kind == AstKind.Literal && child.Children.Count == 0 &&
			IntegerValue.TryParse(child.Value ?? "", out var magnitude))
		{
			var type = context is { } expected && expected.IsInteger() ? expected : PrimitiveType.I32;

			return EmitConstant(type, -magnitude, node);
		}

		var operand = LowerExpression(child, context);

		switch (node.Value)
		{
			case "+" when operand.Type.IsInteger():
				return operand;
			case "-" when operand.Type.IsInteger():
				return EmitBinary(BinaryOperator.Subtract, EmitConstant(operand.Type, 0, node), operand, node);
			case "!" when operand.Type == PrimitiveType.Bool:
				return EmitBinary(BinaryOperator.Equal, operand, EmitConstant(PrimitiveType.Bool, 0, node), node);
			default:
				Unsupported(node, $"Unary operator '{node.Value}'");
				return null!;
		}
	}

	private IrSlot? LowerCall(AstNode node)
	{
		var callee = node.Children[0];
		if (callee.Kind != AstKind.Identifier || node.Children.Any(child => child.Kind == AstKind.GenericArguments))
			Unsupported(node, "Indirect, member or generic calls");

		if (!declarations.Functions.TryGetValue(callee.Value!, out var target))
			Fail(callee, "HP2004", $"Unknown function '{callee.Value}'.");

		var arguments = node.Children.FirstOrDefault(child => child.Kind == AstKind.ArgumentList)?.Children ?? [];
		if (arguments.Count != target.Parameters.Count)
			Fail(node, "HP2005", $"Function '{target.Name}' expects {target.Parameters.Count} arguments.");

		var values = new List<IrSlot>();
		for (var i = 0; i < arguments.Count; i++)
		{
			var argument = arguments[i];
			if (argument.Value is not null)
				Unsupported(argument, "Named arguments");

			var expected = target.Parameters[i].Type;
			values.Add(Convert(LowerExpression(argument.Children.Single(), expected), expected, argument));
		}

		var result = target.ReturnType == PrimitiveType.Void ? null : NewSlot(target.ReturnType);
		Emit(new IrInstruction.Call(result, target.Name, values, node.Span));

		return result;
	}

	private PrimitiveType? NaturalType(AstNode node)
	{
		if (node.Kind == AstKind.Identifier)
		{
			if (Find(node.Value) is { } binding)
				return binding.Slot.Type;
			if (declarations.Globals.TryGetValue(node.Value!, out var global))
				return global.Type;
		}

		if (node.Kind == AstKind.Literal && node.Children.Count == 1 &&
			PrimitiveTypes.TryParse(node.Children[0].Value, out var type))
			return type;

		if (node.Kind == AstKind.Call && node.Children[0].Kind == AstKind.Identifier &&
			declarations.Functions.TryGetValue(node.Children[0].Value!, out var called))
			return called.ReturnType;

		return null;
	}
}
