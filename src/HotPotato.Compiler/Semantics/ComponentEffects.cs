using HotPotato.Compiler.Ir;
using HotPotato.Syntax;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal static class ComponentEffects
{
	public static void Validate(IReadOnlyList<IrFunction> functions,
		Declarations declarations,
		List<SyntaxDiagnostic> diagnostics)
	{
		var instructions = functions.ToDictionary(function => function.Name,
			function => function.Blocks.SelectMany(block => block.Instructions).ToList(),
			StringComparer.Ordinal);
		var violations = functions.ToDictionary(function => function.Name,
			function => Direct(function, declarations.Functions[function.Name], instructions[function.Name]),
			StringComparer.Ordinal);
		var changed = true;

		while (changed)
		{
			changed = false;

			foreach (var (name, body) in instructions)
			{
				var combined = violations[name];
				foreach (var call in body.OfType<IrInstruction.Call>())
					combined |= violations.GetValueOrDefault(call.Function);

				if (combined != violations[name])
				{
					violations[name] = combined;
					changed = true;
				}
			}
		}

		foreach (var (name, effects) in violations)
		foreach (var attribute in declarations.Functions[name]
			         .Declaration.Children.Where(child => child.Kind == AstKind.Attributes)
			         .SelectMany(child => child.Children))
		{
			var reason = attribute.Value switch
			{
				"Pure" or "ReadOnly" when effects.HasFlag(EffectViolation.Mutation) => "modifying observable state",
				"Pure" when effects.HasFlag(EffectViolation.Impure) => "performing an impure operation",
				"NoAlloc" when effects.HasFlag(EffectViolation.Allocation) => "allocating storage",
				"NonBlocking" when effects.HasFlag(EffectViolation.Blocking) =>
					"calling a potentially blocking function",
				_ => null,
			};

			if (reason is not null)
				diagnostics.Add(new("HP2012",
					$"Function '{declarations.Functions[name].Declaration.Value}' violates [{attribute.Value}] by {reason}.",
					attribute.Span));
		}
	}

	private static EffectViolation Direct(IrFunction function,
		FunctionSymbol symbol,
		IReadOnlyList<IrInstruction> instructions)
	{
		var result = EffectViolation.None;

		if (function.ExternalEffects is { } external)
		{
			if ((external & 1) == 0)
				result |= EffectViolation.Impure;
			if ((external & 3) == 0)
				result |= EffectViolation.Mutation;
			if ((external & 4) == 0)
				result |= EffectViolation.Allocation;
			if ((external & 8) == 0)
				result |= EffectViolation.Blocking;

			return result;
		}

		HashSet<int> borrowed = [];
		var index = 0;

		foreach (var parameter in symbol.Parameters)
		{
			if (parameter.Access == ParameterAccess.BorrowMutable)
				borrowed.Add(function.Parameters[index].Index);

			index += parameter.Type.Layout.Count;
		}

		foreach (var instruction in instructions)
		{
			if (instruction is IrInstruction.StoreField or IrInstruction.EmitEvent or IrInstruction.ScheduleJob ||
			    instruction is IrInstruction.AppendList append && borrowed.Contains(append.List.Index))
				result |= EffectViolation.Mutation | EffectViolation.Impure;
			if (instruction is IrInstruction.NewList or IrInstruction.AppendList or IrInstruction.NewString
			    or IrInstruction.CloneString
			    or IrInstruction.DescribeConfigured or IrInstruction.DescribeKeyed
			    or IrInstruction.ConnectEvent or IrInstruction.EmitEvent or IrInstruction.ScheduleJob)
				result |= EffectViolation.Allocation;
		}

		return result;
	}
}
