using System.Numerics;

namespace HotPotato.Compiler.Types;

public static class PrimitiveTypes
{
	public static bool TryParse(string? name, out PrimitiveType type)
	{
		type = name switch
		{
			"void" => PrimitiveType.Void,
			"bool" => PrimitiveType.Bool,
			"i8" => PrimitiveType.I8,
			"i16" => PrimitiveType.I16,
			"i32" => PrimitiveType.I32,
			"i64" => PrimitiveType.I64,
			"u8" => PrimitiveType.U8,
			"u16" => PrimitiveType.U16,
			"u32" => PrimitiveType.U32,
			"u64" => PrimitiveType.U64,
			"string" => PrimitiveType.StringHandle,
			_ => (PrimitiveType)(-1),
		};

		return (int)type >= 0;
	}

	public static PrimitiveType? CommonLosslessType(PrimitiveType left, PrimitiveType right)
	{
		if (left.CanConvertImplicitlyTo(right))
			return right;

		if (right.CanConvertImplicitlyTo(left))
			return left;

		if (!left.IsInteger() || !right.IsInteger())
			return null;

		// If neither input widens to the other, only a wider signed integer can contain both.
		for (var candidate = PrimitiveType.I8; candidate <= PrimitiveType.I64; candidate++)
			if (left.CanConvertImplicitlyTo(candidate) && right.CanConvertImplicitlyTo(candidate))
				return candidate;

		return null;
	}

	extension(PrimitiveType type)
	{
		public bool IsInteger() => type is >= PrimitiveType.I8 and <= PrimitiveType.U64;

		public bool AllowsDebugInvocation() => type is <= PrimitiveType.U64 or PrimitiveType.ComponentDescription;

		public bool IsSigned() => type is >= PrimitiveType.I8 and <= PrimitiveType.I64;

		public bool IsOwnedHandleSlot() => type is PrimitiveType.ListHandle or PrimitiveType.OptionalListHandle
			or PrimitiveType.StringHandle or PrimitiveType.OptionalStringHandle;

		public PrimitiveType OptionalHandle() => type switch
		{
			PrimitiveType.ListHandle or PrimitiveType.OptionalListHandle => PrimitiveType.OptionalListHandle,
			PrimitiveType.StringHandle or PrimitiveType.OptionalStringHandle => PrimitiveType.OptionalStringHandle,
			_ => type,
		};

		public int StorageWidth() => type switch
		{
			PrimitiveType.Void => 0,
			PrimitiveType.Bool => 1,
			PrimitiveType.ComponentDescription => 8,
			PrimitiveType.TimerTick or PrimitiveType.TimerHandle or PrimitiveType.EventHandle or
				PrimitiveType.ListHandle or PrimitiveType.OptionalListHandle or PrimitiveType.StringHandle
				or PrimitiveType.OptionalStringHandle => 8,
			PrimitiveType.TimerCallback => 2,
			_ => type.BitWidth() / 8,
		};

		public int BitWidth() => type switch
		{
			PrimitiveType.I8 or PrimitiveType.U8 => 8,
			PrimitiveType.I16 or PrimitiveType.U16 => 16,
			PrimitiveType.I32 or PrimitiveType.U32 => 32,
			PrimitiveType.I64 or PrimitiveType.U64 => 64,
			_ => throw new ArgumentOutOfRangeException(nameof(type)),
		};

		public bool Fits(BigInteger value)
		{
			if (!type.IsInteger())
				return false;
			var bits = type.BitWidth();

			return type.IsSigned()
				? value >= -(BigInteger.One << (bits - 1)) && value < (BigInteger.One << (bits - 1))
				: value >= 0 && value < (BigInteger.One << bits);
		}

		public bool CanConvertImplicitlyTo(PrimitiveType to)
		{
			if (type == to)
				return true;
			if (!type.IsInteger() || !to.IsInteger())
				return false;

			return type.IsSigned() == to.IsSigned()
				? type.BitWidth() < to.BitWidth()
				: !type.IsSigned() && to.IsSigned() && type.BitWidth() < to.BitWidth();
		}

		public string DisplayName() => type switch
		{
			PrimitiveType.ComponentDescription => "ComponentDescription",
			PrimitiveType.TimerTick => "TimerTick",
			PrimitiveType.TimerHandle => "Timer",
			PrimitiveType.EventHandle => "Event<TimerTick>",
			PrimitiveType.TimerCallback => "void Function(TimerTick)",
			PrimitiveType.ListHandle => "ListHandle",
			PrimitiveType.OptionalListHandle => "OptionalListHandle",
			PrimitiveType.StringHandle => "string",
			PrimitiveType.OptionalStringHandle => "OptionalStringHandle",
			_ => type.ToString().ToLowerInvariant(),
		};
	}
}
