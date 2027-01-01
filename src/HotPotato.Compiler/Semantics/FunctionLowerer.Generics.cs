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
			foreach (var argument in node.Children.FirstOrDefault(child => child.Kind == AstKind.ArgumentList)?.Children ?? [])
			{
				var index = argument.Value is { } name
					? Enumerable.Range(0, target.Parameters.Count)
						.FirstOrDefault(i => target.Parameters[i].Named && target.Parameters[i].Name == name, -1)
					: positional++;
				if (index < 0 || index >= target.Parameters.Count ||
				    argument.Value is null && target.Parameters[index].Named)
					Fail(argument, "HP2005", $"Invalid argument for '{target.Declaration.Value}'.");

				if (target.Parameters[index].Type.GenericParameter is not { Name: var parameter, })
					continue;

				if (InferenceType(argument.Children.Single()) is not { } candidate)
					continue;

				if (arguments.TryGetValue(parameter, out var existing))
				{
					if (existing == candidate)
						continue;

					var common = existing.Scalar is { } left && candidate.Scalar is { } right
						? PrimitiveTypes.CommonLosslessType(left, right)
						: null;
					if (common is null)
						Fail(argument, "HP2002", $"No lossless common type for generic parameter '{parameter}'.");

					arguments[parameter] = common.Value;
				}
				else
					arguments.Add(parameter, candidate);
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

	private GenericConstantArgument ResolveConstantArgument(AstNode node, PrimitiveType type)
	{
		if (node is { Kind: AstKind.Type, Value: { } name, Children.Count: 0, } &&
		    function.GenericConstants?.TryGetValue(name, out var constant) == true)
		{
			if (!constant.Type.CanConvertImplicitlyTo(type))
				Fail(node, "HP2002", $"Cannot convert const parameter '{name}' to {type.DisplayName()} losslessly.");

			return new(type, constant.Value);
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
