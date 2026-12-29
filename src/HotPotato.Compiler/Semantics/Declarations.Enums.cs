using HotPotato.Compiler.Types;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed partial class Declarations
{
	private readonly Dictionary<string, EnumSymbol> enumSpecializations = new(StringComparer.Ordinal);

	private EnumSymbol? BindEnum(
		TypeDefinition definition,
		IReadOnlyList<ValueTypeSymbol> arguments,
		AstNode use)
	{
		var parameters =
			definition.Declaration.Children.FirstOrDefault(child => child.Kind == AstKind.GenericParameters);

		if ((parameters?.Children.Count ?? 0) != arguments.Count)
		{
			Report(use, "HP2005", $"Enum '{definition.Declaration.Value}' has the wrong number of type arguments.");

			return null;
		}

		if (definition.Declaration.Children.Any(child =>
			    child.Kind is AstKind.NumericType or AstKind.GenericConstraintClause or AstKind.Attributes))
		{
			Unsupported(use, "Explicit numeric enum backing types and constraints");

			return null;
		}

		var key = arguments.Count == 0
			? definition.Name
			: $"{definition.Name}<{string.Join(",", arguments.Select(argument => argument.Name))}>";

		if (enumSpecializations.TryGetValue(key, out var cached))
			return cached;

		if (!bindingTypes.Add(definition.Name))
		{
			Report(use, "HP2002", $"Enum '{definition.Declaration.Value}' contains recursive inline storage.");

			return null;
		}

		try
		{
			var cases = definition.Declaration.Children.FirstOrDefault(child => child.Kind == AstKind.EnumCaseList)
				?.Children ?? [];

			if (cases.Count is < 1 or > ushort.MaxValue)
			{
				Report(use, "HP2002", "An enum requires a representable nonempty case list.");

				return null;
			}

			var symbol = new EnumSymbol(key,
				IsCoreResult(definition),
				cases.Count <= byte.MaxValue + 1 ? PrimitiveType.U8 : PrimitiveType.U16)
			{
				DisplayName = definition.Declaration.Value!,
			};
			Dictionary<string, ValueTypeSymbol> substitutions = new(StringComparer.Ordinal);
			for (var i = 0; i < arguments.Count; i++)
				substitutions.Add(parameters!.Children[i].Value!, arguments[i]);

			foreach (var member in cases)
			{
				if (symbol.IsResult && member.Value == "Error" && arguments[1].IsVoid)
					continue;

				var payload = new List<ValueTypeSymbol>();

				if (member.Children is [{ Kind: AstKind.ParameterList, } list])
				{
					foreach (var parameter in list.Children)
					{
						if (parameter is not { Kind: AstKind.Parameter, Children: [var type], })
						{
							Unsupported(parameter, "Named, optional and ownership-qualified enum payload parameters");

							return null;
						}

						if (!TryValueType(type,
							    parameter,
							    out var field,
							    definition.Scope,
							    substitutions: substitutions))
							return null;

						if (field.IsVoid && symbol.IsResult && member.Value == "Ok")
							continue;

						if (field.IsVoid ||
						    field.Layout.Any(word =>
							    word is PrimitiveType.ComponentDescription or PrimitiveType.TimerTick
								    or PrimitiveType.TimerCallback))
						{
							Report(parameter, "HP2002", "An enum payload requires an ordinary value type.");

							return null;
						}

						payload.Add(field);
					}
				}
				else if (member.Children.Count != 0)
				{
					Unsupported(member, "Explicit enum values and case attributes");

					return null;
				}

				if (!symbol.Cases.TryAdd(member.Value!, new(member.Value!, symbol.Cases.Count, payload)))
				{
					Report(member, "HP2003", $"Duplicate enum case '{member.Value}'.");

					return null;
				}
			}

			var remaining = symbol.Cases.Values.Max(@case =>
				@case.Payload.SelectMany(value => value.Layout)
					.Where(word => !word.IsOwnedHandleSlot())
					.Sum(word => word.StorageWidth()));

			foreach (var (word, width) in new[]
			         {
				         (PrimitiveType.U64, 8), (PrimitiveType.U32, 4), (PrimitiveType.U16, 2), (PrimitiveType.U8, 1),
			         })
			{
				while (remaining >= width)
				{
					symbol.Layout.Add(word);
					remaining -= width;
				}
			}

			symbol.HandleOffset = symbol.Layout.Count;

			foreach (var kind in new[]
			         {
				         PrimitiveType.OptionalListHandle, PrimitiveType.OptionalStringHandle,
			         })
			{
				var handles = symbol.Cases.Values.Max(@case =>
					@case.Payload.SelectMany(value => value.Layout).Count(word => word.OptionalHandle() == kind));
				for (var handle = 0; handle < handles; handle++)
					symbol.Layout.Add(kind);
			}

			enumSpecializations.Add(key, symbol);

			return symbol;
		}
		finally
		{
			_ = bindingTypes.Remove(definition.Name);
		}
	}
}
