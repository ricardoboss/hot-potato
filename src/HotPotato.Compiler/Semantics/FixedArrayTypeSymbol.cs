using System.Globalization;
using HotPotato.Compiler.Types;

namespace HotPotato.Compiler.Semantics;

internal sealed class FixedArrayTypeSymbol(ValueTypeSymbol element, int? length, string? lengthParameter)
{
	public ValueTypeSymbol Element { get; } = element;
	public int? Length { get; } = length;
	public string? LengthParameter { get; } = lengthParameter;
	public string Name => $"{Element.Name}[{Length?.ToString(CultureInfo.InvariantCulture) ?? LengthParameter}]";
	public IReadOnlyList<PrimitiveType> Layout { get; } = RepeatLayout(element, length);

	private static IReadOnlyList<PrimitiveType> RepeatLayout(ValueTypeSymbol element, int? length)
	{
		var words = element.Layout;

		return length is { } count && words.Count != 0
			? [.. Enumerable.Range(0, count).SelectMany(_ => words)]
			: [];
	}
}
