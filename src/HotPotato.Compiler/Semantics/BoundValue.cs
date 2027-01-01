using HotPotato.Compiler.Ir;

namespace HotPotato.Compiler.Semantics;

internal sealed record BoundValue(ValueTypeSymbol Type, IReadOnlyList<IrSlot> Slots, string? SymbolicProjection = null)
{
	public static BoundValue Scalar(IrSlot slot) => new(slot.Type, [slot]);
}
