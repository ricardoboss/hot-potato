using HotPotato.Compiler.Ir;

namespace HotPotato.Compiler.Semantics;

internal sealed record BoundValue(ValueTypeSymbol Type, IReadOnlyList<IrSlot> Slots)
{
	public static BoundValue Scalar(IrSlot slot) => new(slot.Type, [slot]);
}
