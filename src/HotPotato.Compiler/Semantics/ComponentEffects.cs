using HotPotato.Compiler.Ir;
using HotPotato.Compiler.Types;
using HotPotato.Syntax;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal static class ComponentEffects
{
	public static Dictionary<string, EffectViolation> Infer(IReadOnlyList<IrFunction> functions,
		Declarations declarations)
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
					combined |= violations.GetValueOrDefault(call.Function, EffectViolation.All);

				if (combined == violations[name])
					continue;

				violations[name] = combined;
				changed = true;
			}
		}

		return violations;
	}

	public static IReadOnlyList<EditorFunctionEffect> Describe(Declarations declarations,
		IReadOnlyDictionary<string, EffectViolation> violations)
	{
		return [.. violations.GroupBy(pair => declarations.Functions[pair.Key].Declaration.Span)
			.Select(group =>
			{
				var combined = group.Aggregate(EffectViolation.None, (current, pair) => current | pair.Value);
				var declaration = declarations.Functions[group.First().Key].Declaration;
				var explicitMayBlock = declaration.Children.Where(child => child.Kind == AstKind.Attributes)
					.SelectMany(child => child.Children).Any(attribute => attribute.Value == "MayBlock");
				List<string> guarantees = [];
				if (!combined.HasFlag(EffectViolation.Impure))
					guarantees.Add("Pure");

				if (!combined.HasFlag(EffectViolation.Mutation))
					guarantees.Add("ReadOnly");

				if (!combined.HasFlag(EffectViolation.Allocation))
					guarantees.Add("NoAlloc");

				return new EditorFunctionEffect(group.Key, combined.HasFlag(EffectViolation.Blocking),
					explicitMayBlock, guarantees);
			})];
	}

	public static void Apply(List<IrFunction> functions,
		Declarations declarations,
		IReadOnlyDictionary<string, EffectViolation> violations,
		List<SyntaxDiagnostic> diagnostics)
	{
		for (var index = 0; index < functions.Count; index++)
		{
			var function = functions[index];
			var symbol = declarations.Functions[function.Name];
			var effects = violations[function.Name];
			var mayBlock = effects.HasFlag(EffectViolation.Blocking);
			functions[index] = function with
			{
				MayBlock = mayBlock,
				DebugCallable = function.DebugCallable && !mayBlock,
			};

			if (function.EntryPoint || function.Initializer is not null || function.ChildDescriptions ||
			    function.ConfigurationChanged)
				RejectBlocking(function.Name, symbol.Declaration.Span);

			foreach (var attribute in symbol.Declaration.Children.Where(child => child.Kind == AstKind.Attributes)
			         .SelectMany(child => child.Children))
			{
				var reason = attribute.Value switch
				{
					"Pure" or "ReadOnly" when effects.HasFlag(EffectViolation.Mutation) => "modifying observable state",
					"Pure" when effects.HasFlag(EffectViolation.Impure) => "performing an impure operation",
					"NoAlloc" when effects.HasFlag(EffectViolation.Allocation) => "allocating storage",
					_ => null,
				};

				if (reason is not null)
					diagnostics.Add(new("HP2012",
						$"Function '{symbol.Declaration.Value}' violates [{attribute.Value}] by {reason}.", attribute.Span));
			}

			foreach (var instruction in function.Blocks.SelectMany(block => block.Instructions))
				switch (instruction)
				{
					case IrInstruction.BindCallback callback:
						RejectBlocking(callback.Function, callback.Span);
						break;
					case IrInstruction.ConnectEvent connection:
						RejectBlocking(connection.Handler, connection.Span);
						break;
					case IrInstruction.ScheduleJob job:
						foreach (var completion in job.Completions)
							RejectBlocking(completion.Function, job.Span);
						break;
				}
		}

		void RejectBlocking(string name, SourceSpan span)
		{
			if (violations.GetValueOrDefault(name, EffectViolation.All).HasFlag(EffectViolation.Blocking))
				diagnostics.Add(new("HP2012",
					$"Function '{name}' may block but this context requires nonblocking execution.", span));
		}
	}

	private static EffectViolation Direct(IrFunction function,
		FunctionSymbol symbol,
		IReadOnlyList<IrInstruction> instructions)
	{
		var result = symbol.Declaration.Children.Where(child => child.Kind == AstKind.Attributes)
			.SelectMany(child => child.Children).Any(attribute => attribute.Value == "MayBlock")
			? EffectViolation.Blocking
			: EffectViolation.None;

		if (function.ExternalEffects is { } external)
		{
			if (!external.HasFlag(NativeEffect.Pure))
				result |= EffectViolation.Impure;
			if (!external.HasFlag(NativeEffect.Pure) && !external.HasFlag(NativeEffect.ReadOnly))
				result |= EffectViolation.Mutation;
			if (!external.HasFlag(NativeEffect.NoAlloc))
				result |= EffectViolation.Allocation;
			if (external.HasFlag(NativeEffect.MayBlock))
				result |= EffectViolation.Blocking;

			return result;
		}

		HashSet<int> borrowed = [];
		var index = 0;

		foreach (var parameter in symbol.Parameters)
		{
			if (parameter.Access == ParameterAccess.BorrowMutable)
				for (var word = 0; word < parameter.Type.Layout.Count; word++)
					borrowed.Add(function.Parameters[index + word].Index);

			index += parameter.Type.Layout.Count;
		}

		// Track aliases conservatively across the entire control-flow graph.
		var changed = true;
		while (changed)
		{
			changed = false;
			foreach (var instruction in instructions)
				if (instruction is IrInstruction.Copy copy && borrowed.Contains(copy.Source.Index))
					changed |= borrowed.Add(copy.Target.Index);
				else if (instruction is IrInstruction.CopyPacked packed && borrowed.Contains(packed.Source.Index))
					changed |= borrowed.Add(packed.Target.Index);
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
