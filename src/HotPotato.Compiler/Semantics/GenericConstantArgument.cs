using System.Numerics;
using HotPotato.Compiler.Types;

namespace HotPotato.Compiler.Semantics;

internal sealed record GenericConstantArgument(PrimitiveType Type, BigInteger? Value, string? Symbol = null);
