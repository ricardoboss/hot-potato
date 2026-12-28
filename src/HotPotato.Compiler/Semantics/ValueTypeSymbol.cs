using HotPotato.Compiler.Types;

namespace HotPotato.Compiler.Semantics;

internal sealed record ValueTypeSymbol(PrimitiveType? Scalar, StructSymbol? Structure)
{
	public string Name => Scalar is { } scalar ? scalar.DisplayName() : Structure!.Name;

	public bool IsVoid => Scalar == PrimitiveType.Void;

	public IReadOnlyList<PrimitiveType> Layout => Structure is { } structure
		? structure.Layout
		: IsVoid
			? []
			: [Scalar!.Value];

	public static implicit operator ValueTypeSymbol(PrimitiveType scalar) => new(scalar, null);
}
