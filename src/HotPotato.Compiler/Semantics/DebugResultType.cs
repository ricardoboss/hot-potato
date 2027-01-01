using System.Text;
using HotPotato.Compiler.Types;

namespace HotPotato.Compiler.Semantics;

internal static class DebugResultType
{
	private const byte Scalar = 0;
	private const byte Structure = 1;
	private const byte Enumeration = 2;
	private const byte List = 3;
	private const byte Array = 4;
	private const int MaxDepth = 8;

	public static byte[]? Describe(ValueTypeSymbol type)
	{
		if (type.Scalar is { } scalar && scalar.AllowsDebugInvocation())
			return null;

		if (!Supported(type, 0))
			return null;

		using var stream = new MemoryStream();
		using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
		Write(writer, type);

		return stream.ToArray();
	}

	public static bool ContainsInlineArray(ValueTypeSymbol type) => type switch
	{
		{ FixedArray: not null, } => true,
		{ ListElement: { } element, } => ContainsInlineArray(element),
		{ Structure: { } structure, } => structure.Fields.Values.Any(field => ContainsInlineArray(field.Type)),
		{ Enumeration: { } enumeration, } => enumeration.Cases.Values
			.Any(member => member.Payload.Any(ContainsInlineArray)),
		_ => false,
	};

	private static bool Supported(ValueTypeSymbol type, int depth)
	{
		if (depth >= MaxDepth)
			return false;

		if (type.FixedArray is { Length: not null, } array)
			return Supported(array.Element, depth + 1);

		if (type.ListElement is { } element)
			return element.Layout.Count != 0 &&
			       element.Layout.All(word => word.IsInteger() || word == PrimitiveType.Bool) &&
			       Supported(element, depth + 1);

		if (type.Structure is { } structure)
			return structure.Fields.Values.All(field => Supported(field.Type, depth + 1));

		if (type.Enumeration is { } enumeration)
			return enumeration.Cases.Values.All(member => member.Payload.All(payload => Supported(payload, depth + 1)));

		return type.Scalar is <= PrimitiveType.U64 or PrimitiveType.StringHandle;
	}

	private static void Write(BinaryWriter writer, ValueTypeSymbol type)
	{
		writer.Write(checked((ushort)type.Layout.Count));
		foreach (var word in type.Layout)
			writer.Write((byte)word);

		if (type.FixedArray is { Length: { } length, } array)
		{
			writer.Write(Array);
			writer.Write(checked((ushort)length));
			Write(writer, array.Element);

			return;
		}
		if (type.ListElement is { } element)
		{
			writer.Write(List);
			Write(writer, element);

			return;
		}

		if (type.Structure is { } structure)
		{
			writer.Write(Structure);
			WriteName(writer, structure.Name);
			writer.Write(checked((ushort)structure.Fields.Count));

			foreach (var field in structure.Fields.Values.OrderBy(field => field.Offset))
			{
				WriteName(writer, field.Name);
				Write(writer, field.Type);
			}

			return;
		}

		if (type.Enumeration is { } enumeration)
		{
			writer.Write(Enumeration);
			writer.Write(checked((ushort)enumeration.Cases.Count));

			foreach (var member in enumeration.Cases.Values.OrderBy(member => member.Tag))
			{
				writer.Write(checked((uint)member.Tag));
				WriteName(writer, member.Name);
				writer.Write(checked((ushort)member.Payload.Count));

				foreach (var payload in member.Payload)
					Write(writer, payload);
			}

			return;
		}

		writer.Write(Scalar);
	}

	private static void WriteName(BinaryWriter writer, string name)
	{
		var bytes = Encoding.UTF8.GetBytes(name);
		writer.Write(checked((ushort)bytes.Length));
		writer.Write(bytes);
	}
}
