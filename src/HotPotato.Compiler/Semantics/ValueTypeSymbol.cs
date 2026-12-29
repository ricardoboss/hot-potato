using HotPotato.Compiler.Types;

namespace HotPotato.Compiler.Semantics;

internal sealed record ValueTypeSymbol(
	PrimitiveType? Scalar,
	StructSymbol? Structure,
	EnumSymbol? Enumeration = null,
	ValueTypeSymbol? ListElement = null,
	string? DescriptionClass = null)
{
	public string Name => ListElement is { } element
		? $"List<{element.Name}>"
		: DescriptionClass ?? (Scalar is { } scalar ? scalar.DisplayName() : Structure?.Name ?? Enumeration!.Name);

	public bool IsOwned => ListElement is not null ||
	                       Scalar is PrimitiveType.ComponentDescription or PrimitiveType.StringHandle ||
	                       Structure?.Fields.Values.Any(member => member.Type.IsOwned) == true ||
	                       Enumeration?.IsOwned == true;

	public bool IsVoid => Scalar == PrimitiveType.Void;

	public bool IsDefaultable => Scalar is { } scalar
		? scalar is not (PrimitiveType.Void or PrimitiveType.ComponentDescription or PrimitiveType.TimerTick or
			PrimitiveType.TimerHandle or PrimitiveType.EventHandle or PrimitiveType.TimerCallback or
			PrimitiveType.ListHandle or PrimitiveType.OptionalListHandle or PrimitiveType.StringHandle
			or PrimitiveType.OptionalStringHandle)
		: Structure?.Fields.Values.All(member => member.Type.IsDefaultable) == true;

	public IReadOnlyList<PrimitiveType> Layout => Structure is { } structure
		? structure.Layout
		: Enumeration is { } enumeration
			? enumeration.Layout
			: IsVoid
				? []
				: [Scalar!.Value];

	public int ByteCount => Layout.Sum(word => word.StorageWidth());

	public static string StructuralIdentity(ValueTypeSymbol type)
	{
		if (type.Structure is { } structure)
		{
			var fields = structure.Fields.Values.Select(field => $"{field.Name}:{StructuralIdentity(field.Type)}");

			return $"{structure.Name}{{{string.Join(",", fields)}}}";
		}

		if (type.Enumeration is { } enumeration)
		{
			var cases = enumeration.Cases.Values.OrderBy(member => member.Tag)
				.Select(member =>
				{
					var payload = string.Join(",", member.Payload.Select(StructuralIdentity));

					return $"{member.Name}:{member.Tag}({payload})";
				});

			return $"{enumeration.Name}{{{string.Join(",", cases)}}}";
		}

		return type.Name;
	}

	public static implicit operator ValueTypeSymbol(PrimitiveType scalar) => new(scalar, null);
}
