using HotPotato.Compiler.Types;
using HotPotato.Syntax.Ast;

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
			result.Add(new(name, CompletionKind.Constant, symbol.Type.DisplayName(),
				Definition: EditorDefinition(symbol.Declaration, symbol.Scope)));
		foreach (var name in editorTypes.Select(symbol => symbol.Declaration.Value).OfType<string>().Distinct())
		{
			var matches = Find(editorTypes, name, scope, DescribeType);
			if (matches.Length == 0)
				matches = FindValueTypes(name, scope);

			if (matches.Length > 0)
				result.Add(new(name, CompletionKind.Type,
					Definition: matches is [var match] ? EditorDefinition(match.Declaration, match.Scope) : null));
		}

		return result;
	}

	internal IReadOnlyList<CompletionSymbol> ImportableTypes(SourceScope scope, string prefix, bool baseClass = false)
	{
		if (prefix.Length == 0)
			return [];

		var result = new List<CompletionSymbol>();
		foreach (var name in editorTypes.Select(type => type.Declaration.Value!)
			         .Where(name => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
			         .Distinct(StringComparer.Ordinal))
		{
			if (Find(editorTypes, name, scope, DescribeType).Length > 0 ||
			    FindValueTypes(name, scope).Length > 0)
				continue;

			foreach (var owner in editorTypes
				         .Where(type => type.Declaration.Value == name)
				         .Select(type => type.Scope?.Source.Namespace)
				         .OfType<string>()
				         .Distinct(StringComparer.Ordinal))
			{
				if (scope.Imports.Contains(owner, StringComparer.Ordinal) || scope.Source.Namespace == owner)
					continue;

				var imported = scope with { Imports = [.. scope.Imports, owner], };
				if (Find(editorTypes, name, imported, DescribeType) is [var match] &&
				    (!baseClass || match.Declaration.Kind == AstKind.Class))
					result.Add(new(name, CompletionKind.Type, owner, owner,
						EditorDefinition(match.Declaration, match.Scope)));
			}
		}

		return result;
	}

	private static (AstNode Declaration, SourceScope? Scope) DescribeType(TypeDefinition type) =>
		(type.Declaration, type.Scope);

	internal static CompletionSymbol FunctionCompletion(FunctionSymbol symbol, bool instance = false) =>
		new(symbol.Declaration.Value!,
			CompletionKind.Function,
			$"{symbol.ReturnType.Name} ({string.Join(", ", symbol.Parameters.Skip(instance ? 1 : 0)
				.Select(parameter => $"{parameter.Type.Name} {parameter.Name}"))})",
			Definition: EditorDefinition(symbol.Declaration, symbol.Scope));

	internal static EditorDefinition? EditorDefinition(AstNode declaration, SourceScope? scope) =>
		scope is null || declaration.Value is not { } name
			? null
			: new(name, scope.Source.Source, declaration, scope.Source.Package == "$sdk");

	internal EditorDefinition? EditorValueMemberDefinition(string typeKey, string name)
	{
		var generic = typeKey.IndexOf('<');
		var key = generic < 0 ? typeKey : typeKey[..generic];
		if (!valueTypes.TryGetValue(key, out var type))
			return null;

		var members = type.Declaration.Kind == AstKind.Enum
			? type.Declaration.Children.FirstOrDefault(child => child.Kind == AstKind.EnumCaseList)?.Children ?? []
			: type.Declaration.Children;
		var member = members.SingleOrDefault(child => child.Value == name &&
			child.Kind is AstKind.Field or AstKind.Property or AstKind.Case);

		return member is null ? null : EditorDefinition(member, type.Scope);
	}

	internal EditorDefinition? EditorTypeDefinition(string name, SourceScope? scope)
	{
		var matches = Find(editorTypes, name, scope, DescribeType);
		if (matches.Length == 0)
			matches = FindValueTypes(name, scope);

		return matches is [var match] ? EditorDefinition(match.Declaration, match.Scope) : null;
	}

	internal IReadOnlyList<CompletionSymbol> QualifiedCompletions(string name, SourceScope scope)
	{
		var types = Find(editorTypes, name, scope, DescribeType);
		if (types is [var type])
			return [new(type.Declaration.Value!, CompletionKind.Type,
				Definition: EditorDefinition(type.Declaration, type.Scope))];

		if (FindFunctions(name, scope) is [var function])
			return [FunctionCompletion(function)];

		if (FindGlobals(name, scope) is [var global])
			return [new(global.Declaration.Value!, CompletionKind.Constant, global.Type.DisplayName(),
				Definition: EditorDefinition(global.Declaration, global.Scope))];

		return [];
	}
}
