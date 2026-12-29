using HotPotato.Compiler.Types;

namespace HotPotato.Compiler.Semantics;

internal sealed partial class Declarations
{
	internal IReadOnlyList<CompletionSymbol> VisibleCompletions(SourceScope? scope)
	{
		var result = new List<CompletionSymbol>();
		foreach (var primitive in Enum.GetValues<PrimitiveType>())
			if (PrimitiveTypes.TryParse(primitive.DisplayName(), out _))
				result.Add(new(primitive.DisplayName(), CompletionKind.Type));
		foreach (var name in Functions.Values.Select(symbol => symbol.Declaration.Value).OfType<string>().Distinct())
		foreach (var symbol in FindFunctions(name, scope))
			result.Add(FunctionCompletion(symbol));
		foreach (var name in Globals.Values.Select(symbol => symbol.Declaration.Value).OfType<string>().Distinct())
		foreach (var symbol in FindGlobals(name, scope))
			result.Add(new(name, CompletionKind.Constant, symbol.Type.DisplayName()));
		foreach (var name in classTypes.Values.Concat(valueTypes.Values)
			         .Select(symbol => symbol.Declaration.Value)
			         .OfType<string>()
			         .Distinct())
			if (FindClasses(name, scope).Length != 0 || FindValueTypes(name, scope).Length != 0)
				result.Add(new(name, CompletionKind.Type));

		return result;
	}

	internal static CompletionSymbol FunctionCompletion(FunctionSymbol symbol, bool instance = false) =>
		new(symbol.Declaration.Value!,
			CompletionKind.Function,
			$"{symbol.ReturnType.Name} ({string.Join(", ", symbol.Parameters.Skip(instance ? 1 : 0)
				.Select(parameter => $"{parameter.Type.Name} {parameter.Name}"))})");
}
