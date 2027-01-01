using HotPotato.Compiler.Types;

namespace HotPotato.Compiler.Semantics;

internal sealed record ValueTypeSymbol(
	PrimitiveType? Scalar,
	StructSymbol? Structure,
	EnumSymbol? Enumeration = null,
	ValueTypeSymbol? ListElement = null,
	string? DescriptionClass = null,
	GenericTypeParameter? GenericParameter = null,
	FixedArrayTypeSymbol? FixedArray = null)
{
	public string Name => GenericParameter?.Name ?? FixedArray?.Name ?? (ListElement is { } element
		? $"List<{element.Name}>"
		: DescriptionClass ?? (Scalar is { } scalar ? scalar.DisplayName() : Structure?.Name ?? Enumeration!.Name));

	public bool IsOwned => this switch
	{
		{ GenericParameter: { } parameter, } => !parameter.Constraints.HasFlag(GenericTypeConstraint.Copyable),
		{ FixedArray: { } array, } => array.Element.IsOwned,
		{ ListElement: not null, } => true,
		{ Scalar: PrimitiveType.ComponentDescription or PrimitiveType.StringHandle, } => true,
		{ Structure: { } structure, } => structure.Fields.Values.Any(member => member.Type.IsOwned),
		{ Enumeration: { } enumeration, } => enumeration.IsOwned,
		_ => false,
	};

	public bool IsVoid => Scalar == PrimitiveType.Void;

	public bool IsDefaultable => this switch
	{
		{ GenericParameter: { } parameter, } => parameter.Constraints.HasFlag(GenericTypeConstraint.Defaultable),
		{ FixedArray: { } array, } => array.Element.IsDefaultable,
		{ Scalar: { } scalar, } => scalar is not (PrimitiveType.Void or PrimitiveType.ComponentDescription
			or PrimitiveType.TimerTick or PrimitiveType.TimerHandle or PrimitiveType.EventHandle
			or PrimitiveType.TimerCallback or PrimitiveType.ListHandle or PrimitiveType.OptionalListHandle
			or PrimitiveType.StringHandle or PrimitiveType.OptionalStringHandle),
		{ Structure: { } structure, } => structure.Fields.Values.All(member => member.Type.IsDefaultable),
		_ => false,
	};

	// Symbolic parameters are only used during definition checking, never in emitted IR.
	public IReadOnlyList<PrimitiveType> Layout => this switch
	{
		{ GenericParameter: not null, } => [],
		{ FixedArray: { } array, } => array.Layout,
		{ Structure: { } structure, } => structure.Layout,
		{ Enumeration: { } enumeration, } => enumeration.Layout,
		{ Scalar: PrimitiveType.Void, } => [],
		_ => [Scalar!.Value],
	};

	public int ByteCount => Layout.Sum(word => word.StorageWidth());

	public static string StructuralIdentity(ValueTypeSymbol type)
	{
		if (type.FixedArray is { } array)
			return $"{StructuralIdentity(array.Element)}[{array.Length}]";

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
