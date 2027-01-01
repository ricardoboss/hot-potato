using System.Numerics;
using HotPotato.Compiler.Ir;

namespace HotPotato.Compiler.Types;

internal static class IntegerValue
{
	public static ulong Encode(PrimitiveType type, BigInteger value)
	{
		if (type == PrimitiveType.Bool ? value != 0 && value != 1 : !type.Fits(value))
			throw new OverflowException($"Value {value} does not fit {type.DisplayName()}.");

		return (ulong)(value < 0 ? value + (BigInteger.One << 64) : value);
	}

	public static BigInteger Decode(PrimitiveType type, ulong bits) =>
		type.IsSigned() && (bits & (1UL << 63)) != 0 ? bits - (BigInteger.One << 64) : bits;

	public static bool TryParse(string text, out BigInteger value)
	{
		var radix = text.StartsWith("0x", StringComparison.Ordinal) ? 16 :
			text.StartsWith("0b", StringComparison.Ordinal) ? 2 : 10;
		var digits = radix == 10 ? text.AsSpan() : text.AsSpan(2);
		value = 0;

		foreach (var ch in digits)
		{
			var digit = ch switch
			{
				>= '0' and <= '9' => ch - '0',
				>= 'a' and <= 'f' => ch - 'a' + 10,
				>= 'A' and <= 'F' => ch - 'A' + 10,
				_ => -1,
			};

			if (digit < 0 || digit >= radix)
				return false;

			value = value * radix + digit;
		}

		return !digits.IsEmpty;
	}

	public static bool IsComparison(BinaryOperator op) =>
		op is >= BinaryOperator.Equal and <= BinaryOperator.GreaterOrEqual;

	public static bool IsShift(BinaryOperator op) => op is BinaryOperator.ShiftLeft or BinaryOperator.ShiftRight;

	public static BigInteger Calculate(BinaryOperator op, BigInteger left, BigInteger right, PrimitiveType type) => op switch
	{
		BinaryOperator.Add => left + right,
		BinaryOperator.Subtract => left - right,
		BinaryOperator.Multiply => left * right,
		BinaryOperator.Divide => left / right,
		BinaryOperator.Remainder => left % right,
		BinaryOperator.Equal => Bool(left == right),
		BinaryOperator.NotEqual => Bool(left != right),
		BinaryOperator.Less => Bool(left < right),
		BinaryOperator.LessOrEqual => Bool(left <= right),
		BinaryOperator.Greater => Bool(left > right),
		BinaryOperator.GreaterOrEqual => Bool(left >= right),
		BinaryOperator.BitAnd => left & right,
		BinaryOperator.BitOr => left | right,
		BinaryOperator.BitXor => left ^ right,
		BinaryOperator.ShiftLeft => Shift(left, right, type, leftShift: true),
		BinaryOperator.ShiftRight => Shift(left, right, type, leftShift: false),
		_ => throw new ArgumentOutOfRangeException(nameof(op)),
	};

	private static BigInteger Shift(BigInteger value, BigInteger count, PrimitiveType type, bool leftShift)
	{
		var width = type.BitWidth();
		if (count < 0 || count >= width)
			throw new OverflowException($"Shift count must be between 0 and {width - 1}.");

		if (!leftShift)
			return value >> (int)count;

		var modulus = BigInteger.One << width;
		var bits = (value << (int)count) & (modulus - 1);

		return type.IsSigned() && bits >= (modulus >> 1) ? bits - modulus : bits;
	}

	private static BigInteger Bool(bool value) => value ? BigInteger.One : BigInteger.Zero;
}
