using HotPotato.Compiler.Types;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed partial class Declarations
{
	private readonly Dictionary<string, StructDefinition> structs = new(StringComparer.Ordinal);
	private readonly Dictionary<string, StructSymbol> specializations = new(StringComparer.Ordinal);
	private readonly HashSet<string> bindingStructs = new(StringComparer.Ordinal);

	public void PredeclareStructs(AstNode root, ProjectSource? project)
	{
		var scope = project is null
			? null
			: new SourceScope(project, [.. root.Children.Where(n => n.Kind == AstKind.Import).Select(n => n.Value!)]);

		foreach (var node in root.Children.Where(node => node.Kind == AstKind.Struct))
		{
			var key = Key(node, scope);
			if (!structs.TryAdd(key, new(key, node, scope)))
				Report(node, "HP2003", $"Duplicate struct '{node.Value}'.");
		}
	}

	private void ValidateStruct(AstNode node, SourceScope? scope)
	{
		var parameters = node.Children.FirstOrDefault(child => child.Kind == AstKind.GenericParameters);
		if (parameters is null)
			_ = BindStruct(structs[Key(node, scope)], [], node);
	}

	public bool TryValueType(
		AstNode? node,
		AstNode fallback,
		out ValueTypeSymbol type,
		SourceScope? scope = null,
		bool allowDescription = false,
		IReadOnlyDictionary<string, ValueTypeSymbol>? substitutions = null)
	{
		type = PrimitiveType.Void;

		if (node is { Kind: AstKind.Type, Value: { } name, })
		{
			if (node.Children.Count == 0 && substitutions?.TryGetValue(name, out var substitution) == true)
			{
				type = substitution;

				return true;
			}

			var definitions = Find(structs.Values,
				name,
				scope,
				definition => (definition.Declaration, definition.Scope));

			if (definitions.Length > 1)
			{
				Report(node, "HP2004", $"Ambiguous struct type '{name}'.");

				return false;
			}

			if (definitions is [var definition])
			{
				var arguments = new List<ValueTypeSymbol>();

				if (node.Children is [{ Kind: AstKind.GenericArguments, } genericArguments])
				{
					foreach (var argument in genericArguments.Children)
					{
						if (!TryValueType(argument, node, out var resolved, scope, substitutions: substitutions))
							return false;

						arguments.Add(resolved);
					}
				}
				else if (node.Children.Count != 0)
				{
					Unsupported(node, "Struct type syntax");

					return false;
				}

				if (BindStruct(definition, arguments, node) is not { } structure)
					return false;

				type = new(null, structure);

				return true;
			}
		}

		if (!TryType(node, fallback, out var primitive, scope, allowDescription))
			return false;

		type = primitive;

		return true;
	}

	private StructSymbol? BindStruct(
		StructDefinition definition,
		IReadOnlyList<ValueTypeSymbol> arguments,
		AstNode use)
	{
		var parameters =
			definition.Declaration.Children.FirstOrDefault(child => child.Kind == AstKind.GenericParameters);

		if ((parameters?.Children.Count ?? 0) != arguments.Count)
		{
			Report(use, "HP2005", $"Struct '{definition.Declaration.Value}' has the wrong number of type arguments.");

			return null;
		}

		if (definition.Declaration.Children.Any(child => child.Kind == AstKind.GenericConstraintClause) ||
		    parameters?.Children.Any(parameter => parameter.Children.Count != 0) == true)
		{
			Unsupported(use, "Constrained and constant-generic structs");

			return null;
		}

		var key = arguments.Count == 0
			? definition.Name
			: $"{definition.Name}<{string.Join(",", arguments.Select(argument => argument.Name))}>";

		if (specializations.TryGetValue(key, out var cached))
			return cached;

		if (!bindingStructs.Add(definition.Name))
		{
			Report(use, "HP2002", $"Struct '{definition.Declaration.Value}' contains recursive inline storage.");

			return null;
		}

		try
		{
			Dictionary<string, ValueTypeSymbol> substitutions = new(StringComparer.Ordinal);
			for (var i = 0; i < arguments.Count; i++)
				substitutions.Add(parameters!.Children[i].Value!, arguments[i]);

			var structure = new StructSymbol(key);

			foreach (var member in definition.Declaration.Children.Where(child =>
				         child.Kind is not (AstKind.Visibility or AstKind.GenericParameters)))
			{
				if (member.Kind is not (AstKind.Field or AstKind.Property) ||
				    member.Children.Any(child => child.Kind is AstKind.Modifier or AstKind.Attributes))
				{
					Unsupported(member, "Struct methods, constructors and modifiers");

					return null;
				}

				var typeNode = member.Children.FirstOrDefault(child => child.Kind == AstKind.Type);

				if (!TryValueType(typeNode, member, out var fieldType, definition.Scope, substitutions: substitutions))
					return null;

				if (fieldType.IsVoid ||
				    fieldType.Layout.Any(word =>
					    word is PrimitiveType.ComponentDescription or PrimitiveType.TimerTick))
				{
					Report(member, "HP2002", "A struct field requires an ordinary value type.");

					return null;
				}

				var field = member.Kind == AstKind.Field;
				var accessors = member.Children.Where(child => child.Kind == AstKind.Accessor).ToList();

				if (member.Children.Any(child =>
					    child.Kind is not (AstKind.Visibility or AstKind.Type or AstKind.Accessor)) ||
				    accessors.Any(accessor => accessor.Children.Count != 0 ||
				                              accessor.Value is not ("get" or "set" or "init")) ||
				    (!field && !accessors.Any(accessor => accessor.Value == "get")))
				{
					Unsupported(member, "Struct field defaults and custom accessors");

					return null;
				}

				var writable = field || accessors.Any(accessor => accessor.Value == "set");
				var initializable = writable || accessors.Any(accessor => accessor.Value == "init");

				if (!structure.Fields.TryAdd(member.Value!,
					    new(member.Value!,
						    fieldType,
						    structure.Layout.Count,
						    Visibility(member) == "public",
						    writable,
						    initializable)))
				{
					Report(member, "HP2003", $"Duplicate struct member '{member.Value}'.");

					return null;
				}

				structure.Layout.AddRange(fieldType.Layout);
			}

			specializations.Add(key, structure);

			return structure;
		}
		finally
		{
			_ = bindingStructs.Remove(definition.Name);
		}
	}
}
