using HotPotato.Compiler.Types;

namespace HotPotato.Compiler.Semantics;

internal sealed record ValueTypeSymbol(PrimitiveType? Scalar, StructSymbol? Structure, EnumSymbol? Enumeration = null)
{
	public string Name => Scalar is { } scalar ? scalar.DisplayName() : Structure?.Name ?? Enumeration!.Name;

	public bool IsVoid => Scalar == PrimitiveType.Void;

	public bool IsDefaultable => Scalar is { } scalar
		? scalar is not (PrimitiveType.Void or PrimitiveType.ComponentDescription or PrimitiveType.TimerTick or
			PrimitiveType.TimerHandle or PrimitiveType.EventHandle or PrimitiveType.TimerCallback)
		: Structure?.Fields.Values.All(member => member.Type.IsDefaultable) == true;

	public IReadOnlyList<PrimitiveType> Layout => Structure is { } structure
		? structure.Layout
		: Enumeration is { } enumeration
			? enumeration.Layout
			: IsVoid
				? []
				: [Scalar!.Value];

	public int ByteCount => Layout.Sum(word => word.StorageWidth());

	public static implicit operator ValueTypeSymbol(PrimitiveType scalar) => new(scalar, null);
}
