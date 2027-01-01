using HotPotato.Compiler.Types;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed partial class Declarations
{
	private readonly List<TypeDefinition> editorTypes = [];
	private readonly Dictionary<string, TypeDefinition> valueTypes = new(StringComparer.Ordinal);
	private readonly Dictionary<string, StructSymbol> specializations = new(StringComparer.Ordinal);
	private readonly HashSet<string> bindingTypes = new(StringComparer.Ordinal);

	public void PredeclareValueTypes(AstNode root, ProjectSource? project, bool trustedSdk = false)
	{
		var scope = project is null
			? null
			: new SourceScope(project, [.. root.Children.Where(n => n.Kind == AstKind.Import).Select(n => n.Value!)]);

		if (editorAnalysis)
			foreach (var node in root.Children.Where(node => node.Kind is AstKind.Class or AstKind.Struct or AstKind.Enum or AstKind.Interface))
				editorTypes.Add(new(Key(node, scope), node, scope));

		foreach (var node in root.Children.Where(node => node.Kind == AstKind.Interface))
			PredeclareInterface(node, scope);

		foreach (var node in root.Children.Where(node => node.Kind == AstKind.Class))
			PredeclareClass(node, scope);

		if (trustedSdk)
			foreach (var node in root.Children.Where(node => node.Kind is AstKind.Class or AstKind.Struct))
				_ = sdkTypes.Add(Qualified(node, scope!));

		foreach (var node in root.Children.Where(node =>
			         node.Kind == AstKind.Enum || node.Kind == AstKind.Struct &&
		         (!trustedSdk || Qualified(node, scope!) is not (
			         "Core.Components.ComponentKey" or "Core.Events.Event" or "Core.Timers.Timer" or
			         "Core.Timers.TimerTick" or "Core.Jobs.Job"))))
		{
			var key = Key(node, scope);
			if (!valueTypes.TryAdd(key, new(key, node, scope)))
				Report(node, "HP2003", $"Duplicate type '{node.Value}'.");
		}
	}

	private void ValidateValueType(AstNode node, SourceScope? scope)
	{
		var parameters = node.Children.FirstOrDefault(child => child.Kind == AstKind.GenericParameters);

		if (parameters is not null)
		{
			if (node.Children.Any(child => child.Kind is AstKind.InterfaceBases or AstKind.Operator or AstKind.Function))
				Unsupported(node, "Interface implementations on generic structs");

			return;
		}

		var definition = valueTypes[Key(node, scope)];
		if (node.Kind == AstKind.Struct)
		{
			if (BindStruct(definition, [], node) is { } structure)
				CollectStructInterfaces(definition, structure);
		}
		else
			_ = BindEnum(definition, [], node);
	}

	private TypeDefinition[] FindValueTypes(string name, SourceScope? scope)
	{
		var definitions = Find(valueTypes.Values,
			name,
			scope,
			definition => (definition.Declaration, definition.Scope));

		if (definitions.Length == 0 && name == "Result")
			return [.. valueTypes.Values.Where(IsCoreResult)];

		if (definitions.Length == 0 && name == "Rejected")
			return [.. valueTypes.Values.Where(definition =>
				definition is { Scope: { Source.Package: "$sdk", Source.Namespace: "Core" }, Declaration.Value: "Rejected" })];

		return definitions;
	}

	private static bool IsCoreResult(TypeDefinition definition) =>
		definition.Scope?.Source is { Package: "$sdk", Namespace: "Core" } &&
		definition.Declaration.Value == "Result";

	public EnumSymbol? FindEnum(string name, SourceScope? scope, AstNode use)
	{
		var definitions = FindValueTypes(name, scope);

		return definitions is [{ Declaration.Kind: AstKind.Enum } definition] &&
		       !definition.Declaration.Children.Any(child => child.Kind == AstKind.GenericParameters)
			? BindEnum(definition, [], use)
			: null;
	}

	public bool TryValueType(
		AstNode? node,
		AstNode fallback,
		out ValueTypeSymbol type,
		SourceScope? scope = null,
		bool allowDescription = false,
		IReadOnlyDictionary<string, ValueTypeSymbol>? substitutions = null,
		IReadOnlyDictionary<string, GenericConstantArgument>? constants = null)
	{
		type = PrimitiveType.Void;
		if (node is { Kind: AstKind.ArrayType, })
			return TryArrayType(node, scope, substitutions, constants, out type);

		if (IsListType(node, scope))
			return TryListType(node!, scope, substitutions, out type);

		if (allowDescription &&
		    node is { Kind: AstKind.Type, Value: { } descriptionName, Children.Count: 0, } &&
		    FindClasses(descriptionName, scope) is [var description] &&
		    IsConcreteDescription(description))
		{
			type = new(PrimitiveType.ComponentDescription, null, DescriptionClass: description.Name);

			return true;
		}

		if (node is { Kind: AstKind.Type, Value: { } sdkName, Children.Count: 0, } &&
		    IsSdkType(sdkName, "Core.Timers.Timer", scope))
		{
			type = PrimitiveType.TimerHandle;

			return true;
		}

		if (node is
		    {
			    Kind: AstKind.Type,
			    Value: { } eventName,
			    Children: [{ Kind: AstKind.GenericArguments, Children: [var payload], }],
		    } &&
		    IsSdkType(eventName, "Core.Events.Event", scope) &&
		    IsSdkType(payload.Value, "Core.Timers.TimerTick", scope))
		{
			type = PrimitiveType.EventHandle;

			return true;
		}

		if (node is
		    {
			    Kind: AstKind.CallableType,
			    Children:
			    [
				    { Kind: AstKind.Type, Value: "void", },
				    {
					    Kind: AstKind.CallableParameterList,
					    Children: [{ Kind: AstKind.CallableParameter, Children: [{ Kind: AstKind.Type, } tick], },],
				    },
			    ],
		    } &&
		    IsSdkType(tick.Value, "Core.Timers.TimerTick", scope))
		{
			type = PrimitiveType.TimerCallback;

			return true;
		}

		if (node is { Kind: AstKind.Type, Value: { } name, })
		{
			if (node.Children.Count == 0 && substitutions?.TryGetValue(name, out var substitution) == true)
			{
				type = substitution;

				return true;
			}

			var definitions = FindValueTypes(name, scope);

			if (definitions.Length > 1)
			{
				Report(node, "HP2004", $"Ambiguous value type '{name}'.");

				return false;
			}

			if (definitions is [var definition])
			{
				var arguments = new List<ValueTypeSymbol>();

				if (node.Children is [{ Kind: AstKind.GenericArguments, } genericArguments])
				{
					foreach (var argument in genericArguments.Children)
					{
						if (!TryValueType(argument, node, out var resolved, scope, substitutions: substitutions, constants: constants))
							return false;

						arguments.Add(resolved);
					}
				}
				else if (node.Children.Count != 0)
				{
					Unsupported(node, "Composite type syntax");

					return false;
				}

				if (definition.Declaration.Kind == AstKind.Struct)
				{
					if (BindStruct(definition, arguments, node) is not { } structure)
						return false;

					type = new(null, structure);
				}
				else
				{
					if (BindEnum(definition, arguments, node) is not { } enumeration)
						return false;

					type = new(null, null, enumeration);
				}

				return true;
			}
		}

		if (!TryType(node, fallback, out var primitive, scope, allowDescription))
			return false;

		type = primitive;

		return true;
	}

	private StructSymbol? BindStruct(
		TypeDefinition definition,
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

		if (!bindingTypes.Add(definition.Name))
		{
			Report(use, "HP2002", $"Struct '{definition.Declaration.Value}' contains recursive inline storage.");

			return null;
		}

		try
		{
			Dictionary<string, ValueTypeSymbol> substitutions = new(StringComparer.Ordinal);
			for (var i = 0; i < arguments.Count; i++)
				substitutions.Add(parameters!.Children[i].Value!, arguments[i]);

			var structure = new StructSymbol(key)
			{
				IsValueKey = definition.Scope is { Source.Package: "$sdk" } sdkScope &&
				             Qualified(definition.Declaration, sdkScope) == "Core.Components.ValueKey",
			};

			foreach (var member in definition.Declaration.Children.Where(child =>
				         child.Kind is not (AstKind.Visibility or AstKind.GenericParameters or AstKind.InterfaceBases or AstKind.Operator or AstKind.Function)))
			{
				if (structure.IsValueKey && member.Kind == AstKind.Constructor)
					continue;

				if (member.Kind is not (AstKind.Field or AstKind.Property) ||
				    member.Children.Any(child => child.Kind is AstKind.Modifier or AstKind.Attributes))
				{
					Unsupported(member, "Struct methods, constructors and modifiers");

					return null;
				}

				var typeNode = member.Children.FirstOrDefault(child => child.Kind is AstKind.Type or AstKind.ArrayType);

				if (!TryValueType(typeNode, member, out var fieldType, definition.Scope, substitutions: substitutions))
					return null;

				if (fieldType.IsVoid && member.Value == "Payload" &&
				    definition.Scope is { Source.Package: "$sdk" } coreScope &&
				    Qualified(definition.Declaration, coreScope) == "Core.Rejected")
					continue;

				if (fieldType.IsVoid ||
				    fieldType.Layout.Any(word =>
					    word is PrimitiveType.ComponentDescription or PrimitiveType.TimerTick
						    or PrimitiveType.TimerCallback))
				{
					Report(member, "HP2002", "A struct field requires an ordinary value type.");

					return null;
				}

				if (structure.IsValueKey && (fieldType.IsOwned || fieldType.Layout.Count == 0 ||
				    fieldType.Layout.Any(word => !word.IsInteger() && word != PrimitiveType.Bool)))
				{
					Report(use, "HP2002", "A value key requires a copyable structural value.");
					return null;
				}

				var field = member.Kind == AstKind.Field;
				var accessors = member.Children.Where(child => child.Kind == AstKind.Accessor).ToList();

				if (member.Children.Any(child =>
					    child.Kind is not (AstKind.Visibility or AstKind.Type or AstKind.ArrayType or AstKind.Accessor)) ||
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
						    initializable,
							Visibility(member) == "internal" ? definition.Scope?.Source.Package : null)))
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
			_ = bindingTypes.Remove(definition.Name);
		}
	}
}
