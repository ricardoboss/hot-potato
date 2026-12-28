using System.Numerics;
using HotPotato.Compiler.Ir;
using HotPotato.Compiler.Types;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed partial class FunctionLowerer
{
	private IrSlot EmitConstant(PrimitiveType type, BigInteger value, AstNode node)
	{
		try
		{
			var bits = IntegerValue.Encode(type, value);
			var target = NewSlot(type);
			known.Add(target.Index, value);
			Emit(new IrInstruction.Constant(target, bits, node.Span));

			return target;
		}
		catch (OverflowException exception)
		{
			Fail(node, "HP2010", exception.Message);

			return null!;
		}
	}

	private IrSlot Convert(IrSlot value, PrimitiveType target, AstNode node, bool explicitCast = false)
	{
		if (value.Type == target)
			return value;

		if (!value.Type.CanConvertImplicitlyTo(target) &&
		    !(explicitCast && value.Type.IsInteger() && target.IsInteger()))
			Fail(node,
				"HP2002",
				$"Cannot convert {value.Type.DisplayName()} to {target.DisplayName()} without a checked cast.");

		if (known.TryGetValue(value.Index, out var constant))
			return EmitConstant(target, constant, node);

		var result = NewSlot(target);
		Emit(new IrInstruction.Convert(result, value, node.Span));

		return result;
	}

	private IrSlot EmitBinary(BinaryOperator op, IrSlot left, IrSlot right, AstNode node)
	{
		if (left.Type != right.Type)
		{
			if (left.Type.CanConvertImplicitlyTo(right.Type))
				left = Convert(left, right.Type, node);
			else if (right.Type.CanConvertImplicitlyTo(left.Type))
				right = Convert(right, left.Type, node);
			else
				Fail(node, "HP2002", "Operands have no supported lossless common type.");
		}

		var comparison = IntegerValue.IsComparison(op);
		if (!left.Type.IsInteger() &&
		    !(left.Type == PrimitiveType.Bool && op is BinaryOperator.Equal or BinaryOperator.NotEqual))
			Fail(node, "HP2002", "Operator requires compatible integer operands.");

		var type = comparison ? PrimitiveType.Bool : left.Type;
		if (op is BinaryOperator.Divide or BinaryOperator.Remainder &&
		    known.TryGetValue(right.Index, out var divisor) &&
		    divisor.IsZero)
			Fail(node, "HP2010", "Division by zero in a compile-time expression.");

		if (known.TryGetValue(left.Index, out var a) && known.TryGetValue(right.Index, out var b))
		{
			try
			{
				return EmitConstant(type, IntegerValue.Calculate(op, a, b), node);
			}
			catch (DivideByZeroException)
			{
				Fail(node, "HP2010", "Division by zero in a compile-time expression.");
			}
		}

		var result = NewSlot(type);
		Emit(new IrInstruction.Binary(result, op, left, right, node.Span));

		return result;
	}
}
