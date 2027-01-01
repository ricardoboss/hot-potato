using System.Globalization;
using HotPotato.Compiler.Types;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed partial class FunctionLowerer
{
	private FunctionSymbol? ResolveCall(AstNode node)
	{
		var target = ResolveFunction(node.Children[0]);
		var explicitArguments = node.Children.FirstOrDefault(child => child.Kind == AstKind.GenericArguments);

		if (target is not { IsGenericDefinition: true, GenericArguments: not null })
		{
			if (explicitArguments is not null)
				Fail(explicitArguments, "HP2005", "Type arguments require a generic function.");

			return target;
		}

		var arguments = new Dictionary<string, ValueTypeSymbol>(StringComparer.Ordinal);
		var constants = new Dictionary<string, GenericConstantArgument>(StringComparer.Ordinal);
		var ordered = target.Declaration.Children.Single(child => child.Kind == AstKind.GenericParameters).Children;
		if (explicitArguments is not null)
		{
			if (explicitArguments.Children.Count != ordered.Count)
				Fail(explicitArguments, "HP2005", $"Function '{target.Declaration.Value}' has the wrong number of generic arguments.");

			for (var index = 0; index < ordered.Count; index++)
			{
				var parameter = ordered[index].Value!;
				var argument = explicitArguments.Children[index];
				if (target.GenericConstants?.TryGetValue(parameter, out var constant) == true)
					constants.Add(parameter, ResolveConstantArgument(argument, constant.Type));
				else
					arguments.Add(parameter, TypeOf(argument));
			}
		}
		else
		{
			var positional = 0;
			HashSet<string> invariant = [];
			foreach (var argument in node.Children.FirstOrDefault(child => child.Kind == AstKind.ArgumentList)?.Children ?? [])
			{
				var index = argument.Value is { } name
					? Enumerable.Range(0, target.Parameters.Count)
						.FirstOrDefault(i => target.Parameters[i].Named && target.Parameters[i].Name == name, -1)
					: positional++;
				if (index < 0 || index >= target.Parameters.Count ||
				    argument.Value is null && target.Parameters[index].Named)
					Fail(argument, "HP2005", $"Invalid argument for '{target.Declaration.Value}'.");

				if (InferenceType(argument.Children.Single()) is { } candidate)
					InferGenericArgument(target.Parameters[index].Type, candidate, arguments, constants,
						target.GenericConstants, invariant, argument);

			}

			if (ordered.Select(parameter => parameter.Value!).FirstOrDefault(name =>
				    !arguments.ContainsKey(name) && !constants.ContainsKey(name)) is { } missing)
				Fail(node, "HP2005", $"Cannot infer generic parameter '{missing}'; supply type arguments explicitly.");
		}

		var specialized = declarations.SpecializeFunction(target, arguments, constants, node, function.IsGenericDefinition) ??
		                  throw new LoweringException();
		if (explicitArguments is null && inferredGenerics is not null)
		{
			var label = "<" + string.Join(", ", ordered.Select(parameter =>
				arguments.TryGetValue(parameter.Value!, out var type)
					? type.Name
					: constants[parameter.Value!].Value?.ToString(CultureInfo.InvariantCulture) ?? "?")) + ">";
			inferredGenerics.Add(new(node.Children[0].Span, label));
		}

		return specialized;
	}

	private void InferGenericArgument(
		ValueTypeSymbol pattern,
		ValueTypeSymbol candidate,
		Dictionary<string, ValueTypeSymbol> types,
		Dictionary<string, GenericConstantArgument> constants,
		IReadOnlyDictionary<string, GenericConstantArgument>? parameters,
		HashSet<string> invariant,
		AstNode use,
		bool exact = false)
	{
		if (pattern.FixedArray is { } array)
		{
			var actual = candidate.FixedArray;
			if (actual is null)
				Fail(use, "HP2002", "A fixed array argument is required.");

			if (array.LengthParameter is { } name && parameters?.TryGetValue(name, out var parameter) == true)
			{
				if (actual.Length is { } length && !parameter.Type.Fits(length))
					Fail(use, "HP2002", $"Array length does not fit const parameter '{name}'.");

				var inferred = new GenericConstantArgument(parameter.Type, actual.Length, actual.LengthParameter);
				if (constants.TryGetValue(name, out var existing) && existing != inferred)
					Fail(use, "HP2002", $"Array lengths disagree for const parameter '{name}'.");

				constants[name] = inferred;
			}
			else if (array.Length != actual.Length || array.LengthParameter != actual.LengthParameter)
				Fail(use, "HP2002", "Fixed array lengths must match.");

			InferGenericArgument(array.Element, actual.Element, types, constants, parameters, invariant, use, exact: true);

			return;
		}
		if (pattern.GenericParameter is not { Name: var typeName, })
			return;

		if (!types.TryGetValue(typeName, out var previous))
		{
			types.Add(typeName, candidate);
			if (exact)
				invariant.Add(typeName);

			return;
		}
		if (previous == candidate)
		{
			if (exact)
				invariant.Add(typeName);

			return;
		}
		if (invariant.Contains(typeName))
		{
			if (!exact && candidate.Scalar is { } source && previous.Scalar is { } target &&
			    source.CanConvertImplicitlyTo(target))
				return;

			Fail(use, "HP2002", $"Array element type must match generic parameter '{typeName}'.");
		}
		if (exact)
		{
			if (previous.Scalar is not { } source || candidate.Scalar is not { } target ||
			    !source.CanConvertImplicitlyTo(target))
				Fail(use, "HP2002", $"Array element type must match generic parameter '{typeName}'.");

			types[typeName] = candidate;
			invariant.Add(typeName);

			return;
		}
		var common = previous.Scalar is { } left && candidate.Scalar is { } right
			? PrimitiveTypes.CommonLosslessType(left, right)
			: null;
		if (common is null)
			Fail(use, "HP2002", $"No lossless common type for generic parameter '{typeName}'.");

		types[typeName] = common.Value;
	}

	private GenericConstantArgument ResolveConstantArgument(AstNode node, PrimitiveType type)
	{
		if (node is { Kind: AstKind.Type, Value: { } name, Children.Count: 0, } &&
		    function.GenericConstants?.TryGetValue(name, out var constant) == true)
		{
			if (!constant.Type.CanConvertImplicitlyTo(type))
				Fail(node, "HP2002", $"Cannot convert const parameter '{name}' to {type.DisplayName()} losslessly.");

			return new(type, constant.Value, constant.Symbol);
		}

		if (!IntegerValue.TryParse(node.Value ?? "", out var value) || node.Kind != AstKind.Literal)
			Fail(node, "HP2005", "A const argument requires a compile-time integer.");

		if (node.Children is [var declared] &&
		    (TypeOf(declared).Scalar is not { } declaredType || !declaredType.CanConvertImplicitlyTo(type)))
			Fail(node, "HP2002", $"The const argument must convert to {type.DisplayName()} losslessly.");

		if (!type.Fits(value))
			Fail(node, "HP2010", $"Const argument does not fit {type.DisplayName()}.");

		return new(type, value);
	}

	private ValueTypeSymbol? InferenceType(AstNode expression)
	{
		if (expression is { Kind: AstKind.Literal, Children.Count: 0, Value: "true" or "false", })
			return PrimitiveType.Bool;

		if (expression is { Kind: AstKind.Literal, Children.Count: 0, } &&
		    IntegerValue.TryParse(expression.Value ?? "", out _))
			return PrimitiveType.I32;

		if (expression is { Kind: AstKind.Unary, Value: "move" or "borrow" or "borrow mutable" or "-" or "+", })
			return InferenceType(expression.Children.Single());

		return NaturalType(expression);
	}
}
