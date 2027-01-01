using System.Globalization;
using HotPotato.Compiler.Types;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed partial class Declarations
{
	private const int MaxFunctionSpecializations = 128;
	private readonly Dictionary<string, int> functionSpecializationCounts = new(StringComparer.Ordinal);

	public Queue<FunctionSymbol> PendingSpecializations { get; } = new();

	private (Dictionary<string, ValueTypeSymbol> Types, Dictionary<string, GenericConstantArgument> Constants)?
		GenericParameters(AstNode node)
	{
		var parameters = node.Children.Single(child => child.Kind == AstKind.GenericParameters).Children;
		var constraints = node.Children.Where(child => child.Kind == AstKind.GenericConstraintClause)
			.ToDictionary(child => child.Value!, StringComparer.Ordinal);
		var types = new Dictionary<string, ValueTypeSymbol>(StringComparer.Ordinal);
		var constants = new Dictionary<string, GenericConstantArgument>(StringComparer.Ordinal);
		foreach (var parameter in parameters)
		{
			var name = parameter.Value!;
			if (types.ContainsKey(name) || constants.ContainsKey(name))
			{
				Report(parameter, "HP2003", $"Duplicate generic parameter '{name}'.");

				return null;
			}

			if (constraints.TryGetValue(name, out var clause) &&
			    clause.Children is [{ Value: "const", }, { Kind: AstKind.IntegerType, Value: var integerName, }] &&
			    PrimitiveTypes.TryParse(integerName, out var integerType) && integerType.IsInteger())
			{
				constants.Add(name, new(integerType, null));

				continue;
			}

			var kinds = GenericTypeConstraint.None;
			foreach (var constraint in clause?.Children ?? [])
			{
				var kind = constraint.Value switch
				{
					"copyable" => GenericTypeConstraint.Copyable,
					"defaultable" => GenericTypeConstraint.Defaultable,
					"class" => GenericTypeConstraint.Class,
					"struct" => GenericTypeConstraint.Struct,
					"enum" => GenericTypeConstraint.Enum,
					_ => GenericTypeConstraint.None,
				};
				if (kind == GenericTypeConstraint.None || constraint.Children.Count != 0)
				{
					Unsupported(constraint, "SDK interface constraints");

					return null;
				}

				if (kinds.HasFlag(kind))
				{
					Report(constraint, "HP2003", $"Duplicate generic constraint '{constraint.Value}'.");

					return null;
				}

				kinds |= kind;
			}

			if (!kinds.HasFlag(GenericTypeConstraint.Copyable))
			{
				Unsupported(parameter, "Generic type parameters without the copyable constraint");

				return null;
			}

			if (kinds.HasFlag(GenericTypeConstraint.Class) ||
			    kinds.HasFlag(GenericTypeConstraint.Struct) && kinds.HasFlag(GenericTypeConstraint.Enum))
			{
				Report(parameter, "HP2002", $"Generic parameter '{name}' has incompatible type constraints.");

				return null;
			}

			types.Add(name, new(null, null, GenericParameter: new(name, kinds)));
		}

		return (types, constants);
	}

	private static string? MissingConstraint(ValueTypeSymbol type, GenericTypeConstraint constraints)
	{
		if (constraints.HasFlag(GenericTypeConstraint.Copyable) && (type.IsOwned || type.IsVoid))
			return "copyable";

		if (constraints.HasFlag(GenericTypeConstraint.Defaultable) && !type.IsDefaultable)
			return "defaultable";

		if (constraints.HasFlag(GenericTypeConstraint.Struct) && type.Structure is null &&
		    type.GenericParameter?.Constraints.HasFlag(GenericTypeConstraint.Struct) != true)
			return "struct";

		if (constraints.HasFlag(GenericTypeConstraint.Enum) && type.Enumeration is null &&
		    type.GenericParameter?.Constraints.HasFlag(GenericTypeConstraint.Enum) != true)
			return "enum";

		return null;
	}

	public FunctionSymbol? SpecializeFunction(
		FunctionSymbol template,
		IReadOnlyDictionary<string, ValueTypeSymbol> arguments,
		IReadOnlyDictionary<string, GenericConstantArgument> constants,
		AstNode use,
		bool checkingDefinition)
	{
		foreach (var (parameterName, type) in arguments)
		{
			var parameter = template.GenericArguments![parameterName].GenericParameter!;
			var constraints = parameter.Constraints;
			var failure = MissingConstraint(type, constraints);
			if (failure is null)
				continue;

			Report(use, "HP2002", $"Type '{type.Name}' does not satisfy the {failure} constraint on '{parameterName}'.");

			return null;
		}

		var parameters = template.Declaration.Children.Single(child => child.Kind == AstKind.GenericParameters).Children;
		var key = string.Join(",", parameters.Select(parameter =>
			arguments.TryGetValue(parameter.Value!, out var type)
				? type.Name
				: constants[parameter.Value!].Value?.ToString(CultureInfo.InvariantCulture) ?? "?"));
		var name = $"{template.Name}<{key}>";
		if (!checkingDefinition && Functions.TryGetValue(name, out var existing))
			return existing;

		var count = functionSpecializationCounts.GetValueOrDefault(template.Name);
		if (!checkingDefinition && count >= MaxFunctionSpecializations)
		{
			Report(use, "HP2002", $"Generic function '{template.Declaration.Value}' exceeds the specialization limit.");

			return null;
		}

		var symbol = BindFunction(template.Declaration,
			template.Scope,
			component: template.Component,
			contract: template.ClassContract,
			specializationName: name,
			typeArguments: arguments,
			constantArguments: constants);
		if (symbol is not null && !checkingDefinition)
		{
			Functions.Add(name, symbol);
			template.Component?.SpecializedMethods.Add(symbol);
			PendingSpecializations.Enqueue(symbol);
			functionSpecializationCounts[template.Name] = count + 1;
		}

		return symbol;
	}
}
