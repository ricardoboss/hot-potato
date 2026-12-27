using System.Numerics;

namespace HotPotato.Compiler.Types;

public enum PrimitiveType
{
    Void,
    Bool,
    I8, I16, I32, I64,
    U8, U16, U32, U64,
}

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
            _ => (PrimitiveType)(-1)
        };
        return (int)type >= 0;
    }

    public static bool IsInteger(this PrimitiveType type) => type is >= PrimitiveType.I8 and <= PrimitiveType.U64;

    public static bool IsSigned(this PrimitiveType type) => type is >= PrimitiveType.I8 and <= PrimitiveType.I64;

    public static int BitWidth(this PrimitiveType type) => type switch
    {
        PrimitiveType.I8 or PrimitiveType.U8 => 8,
        PrimitiveType.I16 or PrimitiveType.U16 => 16,
        PrimitiveType.I32 or PrimitiveType.U32 => 32,
        PrimitiveType.I64 or PrimitiveType.U64 => 64,
        _ => throw new ArgumentOutOfRangeException(nameof(type)),
    };

    public static bool Fits(this PrimitiveType type, BigInteger value)
    {
        if (!type.IsInteger())
            return false;
        var bits = type.BitWidth();
        return type.IsSigned()
            ? value >= -(BigInteger.One << (bits - 1)) && value < (BigInteger.One << (bits - 1))
            : value >= 0 && value < (BigInteger.One << bits);
    }

    public static bool CanConvertImplicitlyTo(this PrimitiveType from, PrimitiveType to)
    {
        if (from == to)
            return true;
        if (!from.IsInteger() || !to.IsInteger())
            return false;
        return from.IsSigned() == to.IsSigned()
            ? from.BitWidth() < to.BitWidth()
            : !from.IsSigned() && to.IsSigned() && from.BitWidth() < to.BitWidth();
    }

    public static string DisplayName(this PrimitiveType type) => type.ToString().ToLowerInvariant();
}
