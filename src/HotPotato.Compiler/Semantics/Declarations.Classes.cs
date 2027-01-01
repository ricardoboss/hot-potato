using HotPotato.Compiler.Types;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed partial class Declarations
{
	private readonly Dictionary<string, TypeDefinition> classTypes = new(StringComparer.Ordinal);

	private void PredeclareClass(AstNode node, SourceScope? scope)
	{
		var key = Key(node, scope);

		if (!classTypes.TryAdd(key, new(key, node, scope)))
			Report(node, "HP2003", $"Duplicate class '{node.Value}'.");
	}

	private TypeDefinition[] FindClasses(string name, SourceScope? scope) =>
		Find(classTypes.Values, name, scope, definition => (definition.Declaration, definition.Scope));

	private static bool IsSdkDescriptionProperty(TypeDefinition definition, AstNode member) =>
		definition.Scope is { Source.Package: "$sdk", } scope &&
		member.Kind == AstKind.Property &&
		(Qualified(definition.Declaration, scope), member.Value) is
		("Core.Components.ComponentState", "Description") or ("Core.Components.ComponentDescription", "Key");

	private static bool HasModifier(AstNode node, string modifier) =>
		node.Children.Any(child => child.Kind == AstKind.Modifier && child.Value == modifier);

	private IReadOnlyList<ClassMethodContract>? BindClassMethods(AstNode node, SourceScope? scope)
	{
		var definition = classTypes[Key(node, scope)];
		var placeholders = GenericClassParameters(definition)
			.ToDictionary(
				parameter => parameter,
				parameter => $"!{parameter}",
				StringComparer.Ordinal);
		var contracts = BindClassContract(definition, placeholders, new Dictionary<string, ValueTypeSymbol>(), []);

		return contracts is null ? null : [.. contracts.Values];
	}

	private Dictionary<string, ClassMethodContract>? BindClassContract(
		TypeDefinition definition,
		IReadOnlyDictionary<string, string> substitutions,
		IReadOnlyDictionary<string, ValueTypeSymbol> valueArguments,
		HashSet<string> path)
	{
		var node = definition.Declaration;

		if (!path.Add(definition.Name))
		{
			Report(node, "HP2002", $"Inheritance cycle involving '{node.Value}'.");

			return null;
		}

		Dictionary<string, ClassMethodContract> methods = new(StringComparer.Ordinal);
		var baseClass = node.Children.FirstOrDefault(child => child.Kind == AstKind.BaseClass);

		if (baseClass is not null)
		{
			var bases = FindClasses(baseClass.Value!, definition.Scope);

			if (bases is not [var parent])
			{
				Report(baseClass, "HP2004", $"Unknown or ambiguous base class '{baseClass.Value}'.");

				return null;
			}

			if (!HasModifier(parent.Declaration, "abstract") ||
			    parent.Declaration.Children.Any(child =>
				    child.Kind is AstKind.Field or AstKind.Property or AstKind.Constructor &&
				    !IsSdkDescriptionProperty(parent, child)))
			{
				Unsupported(baseClass, "Inheriting concrete class storage");

				return null;
			}

			var arguments = baseClass.Children.SingleOrDefault()?.Children ?? [];
			var parameters = GenericClassParameters(parent);

			if (arguments.Count != parameters.Count)
			{
				Report(baseClass, "HP2005", $"Class '{baseClass.Value}' has the wrong number of type arguments.");

				return null;
			}

			Dictionary<string, string> bound = new(StringComparer.Ordinal);
			Dictionary<string, ValueTypeSymbol> boundValues = new(StringComparer.Ordinal);

			foreach (var (parameter, argument) in parameters.Zip(arguments))
			{
				var identity = TypeIdentity(argument, definition.Scope, substitutions);
				bound.Add(parameter, identity);

				if (identity.Contains('!') ||
				    (argument.Value is { } className &&
				     FindClasses(className, definition.Scope) is [var classDefinition] &&
				     !IsConcreteDescription(classDefinition)) ||
				    (argument.Value is { } parameterName &&
				     substitutions.ContainsKey(parameterName) &&
				     !valueArguments.ContainsKey(parameterName)))
					continue;

				if (!TryValueType(argument,
					    baseClass,
					    out var value,
					    definition.Scope,
					    allowDescription: true,
					    substitutions: valueArguments))
					return null;

				boundValues.Add(parameter, value);
			}

			if (BindClassContract(parent, bound, boundValues, path) is not { } inherited)
				return null;

			methods = inherited;
		}

		var abstractClass = HasModifier(node, "abstract");
		var valid = true;
		HashSet<string> declared = new(StringComparer.Ordinal);

		foreach (var method in node.Children.Where(child => child.Kind == AstKind.Function))
		{
			var name = method.Value!;

			if (!declared.Add(name))
			{
				Unsupported(method, "Function overloads");
				valid = false;

				continue;
			}

			var signature = MethodSignature(method, definition.Scope, substitutions);
			var isAbstract = HasModifier(method, "abstract");
			var isOverride = HasModifier(method, "override");
			var isVirtual = HasModifier(method, "virtual");

			if (definition.Scope?.Source.Package != "$sdk" &&
			    method.Children
				    .Where(child => child.Kind == AstKind.Attributes)
				    .SelectMany(child => child.Children)
				    .Any(attribute => attribute.Value is "Children" or "Initialize" or "ConfigurationChanged"))
			{
				Report(method, "HP2002", "Lifecycle contracts are declared by the SDK base classes.");
				valid = false;

				continue;
			}

			if (isAbstract && (!abstractClass || HasModifier(method, "static") || Visibility(method) == "private"))
			{
				Report(method,
					"HP2002",
					"An abstract method must be a non-private instance method of an abstract class.");
				valid = false;

				continue;
			}

			if (isVirtual && (HasModifier(method, "static") || Visibility(method) == "private"))
			{
				Report(method, "HP2002", "A virtual method must be a non-private instance method.");
				valid = false;

				continue;
			}

			if (methods.TryGetValue(name, out var previous))
			{
				if (!isOverride)
				{
					Report(method, "HP2002", $"Method '{name}' must explicitly override the inherited declaration.");
					valid = false;

					continue;
				}

				if (!previous.Overrideable ||
				    signature != previous.Signature ||
				    Visibility(method) != Visibility(previous.Declaration) ||
				    HasModifier(method, "static"))
				{
					Report(method, "HP2002", $"Method '{name}' does not match an overridable inherited declaration.");
					valid = false;

					continue;
				}

				methods[name] = new(
					InheritAttributes(method, previous.Declaration),
					signature,
					isAbstract,
					true,
					definition,
					valueArguments);
			}
			else
			{
				if (isOverride)
				{
					Report(method, "HP2002", $"Method '{name}' has no inherited declaration to override.");
					valid = false;

					continue;
				}

				methods.Add(name,
					new(method, signature, isAbstract, isAbstract || isVirtual, definition, valueArguments));
			}
		}

		if (!abstractClass)
			foreach (var method in methods.Values.Where(method => method.Abstract))
			{
				Report(node, "HP2002", $"Class '{node.Value}' must override '{method.Declaration.Value}'.");
				valid = false;
			}

		var visibleMethods = methods.Keys.ToHashSet(StringComparer.Ordinal);
		foreach (var name in declared)
			if (methods.TryGetValue(name, out var method) && method.DeclaringType == definition)
				methods[name] = method with
				{
					VisibleMethods = visibleMethods,
				};

		_ = path.Remove(definition.Name);

		return valid ? methods : null;
	}

	private static IReadOnlyList<string> GenericClassParameters(TypeDefinition definition) =>
	[
		..
		definition.Declaration.Children.FirstOrDefault(child => child.Kind == AstKind.GenericParameters)
			?
			.Children.Select(parameter => parameter.Value!) ?? []
	];

	private string MethodSignature(
		AstNode method,
		SourceScope? scope,
		IReadOnlyDictionary<string, string> substitutions)
	{
		var genericParameters = method.Children.FirstOrDefault(child => child.Kind == AstKind.GenericParameters);
		var methodSubstitutions = new Dictionary<string, string>(substitutions, StringComparer.Ordinal);
		var genericContract = "";
		if (genericParameters is not null)
		{
			var index = 0;
			foreach (var parameter in genericParameters.Children)
				if (!methodSubstitutions.TryAdd(parameter.Value!, $"!method:{index++}"))
					Report(parameter, "HP2003", "A method generic parameter cannot shadow a class generic parameter.");

			var clauses = method.Children.Where(child => child.Kind == AstKind.GenericConstraintClause)
				.ToDictionary(child => child.Value!, StringComparer.Ordinal);
			genericContract = "<" + string.Join(";", genericParameters.Children.Select(parameter =>
				clauses.TryGetValue(parameter.Value!, out var clause)
					? string.Join(",", clause.Children.Select(child => TypeIdentity(child, scope, methodSubstitutions))
						.Order(StringComparer.Ordinal))
					: "")) + ">";
		}

		var result = method.Children.Where(child => child.Kind is AstKind.Type or AstKind.NullableType or
				AstKind.ArrayType or AstKind.CallableType or AstKind.AccessMode)
			.Select(child => TypeIdentity(child, scope, methodSubstitutions));
		var parameters = method.Children.FirstOrDefault(child => child.Kind == AstKind.ParameterList);
		var arguments = parameters?.Children.Select(ParameterIdentity) ?? [];

		return genericContract + string.Join(";", result) + "(" + string.Join(";", arguments) + ")";

		string ParameterIdentity(AstNode parameter) => parameter.Kind == AstKind.NamedParameters
			? "{" +
			  string.Join(";", parameter.Children.Select(child => child.Value + ":" + ParameterIdentity(child))) +
			  "}"
			: string.Join(":",
				parameter.Children.Where(child => child.Kind is AstKind.Type or AstKind.NullableType or
						AstKind.ArrayType or AstKind.CallableType or AstKind.AccessMode)
					.Select(child => TypeIdentity(child, scope, methodSubstitutions)));
	}

	private string TypeIdentity(AstNode node, SourceScope? scope, IReadOnlyDictionary<string, string> substitutions)
	{
		var name = node.Value ?? "";
		if (node.Kind == AstKind.Identifier && substitutions.TryGetValue(name, out var constant))
			return constant;

		if (node.Kind == AstKind.Type)
		{
			if (node.Children.Count == 0 && substitutions.TryGetValue(name, out var bound))
				return bound;

			var definitions = Find(classTypes.Values.Concat(valueTypes.Values),
				name,
				scope,
				typeDefinition => (typeDefinition.Declaration, typeDefinition.Scope));

			if (definitions.Length == 0 && name is "Result" or "Rejected")
				definitions = FindValueTypes(name, scope);

			if (definitions is [var definition])
				name = definition.Name;
			else if (definitions.Length > 1)
				Report(node, "HP2004", $"Ambiguous type '{name}'.");
			else if (IsListType(node, scope))
				name = "Core.List";
			else if (sdkTypes.FirstOrDefault(qualified => IsSdkType(name, qualified, scope)) is { } sdkType)
				name = sdkType;
			else if (!PrimitiveTypes.TryParse(name, out _) && name is not ("string" or "char" or "f32" or "f64"))
				Report(node, "HP2004", $"Unknown type '{name}'.");

			if (node.Children is [{ Kind: AstKind.GenericArguments, } generic])
				return name +
				       "<" +
				       string.Join(",",
					       generic.Children.Select(child =>
						       TypeIdentity(child, scope, substitutions))) +
				       ">";

			return name;
		}

		return node.Kind +
		       ":" +
		       name +
		       "[" +
		       string.Join(",",
			       node.Children.Select(child =>
				       TypeIdentity(child, scope, substitutions))) +
		       "]";
	}

	private static AstNode InheritAttributes(AstNode method, AstNode inherited)
	{
		var own = method.Children.Where(child => child.Kind == AstKind.Attributes)
			.SelectMany(child => child.Children)
			.ToList();
		foreach (var attribute in inherited.Children.Where(child => child.Kind == AstKind.Attributes)
			         .SelectMany(child => child.Children))
			if (attribute.Value != "MayBlock" && !own.Any(child => child.Value == attribute.Value))
				own.Add(attribute with
				{
					Span = method.Span,
				});

		return method with
		{
			Children =
			[
				new(AstKind.Attributes, method.Span, null, own),
				.. method.Children.Where(child => child.Kind != AstKind.Attributes)
			],
		};
	}
}
