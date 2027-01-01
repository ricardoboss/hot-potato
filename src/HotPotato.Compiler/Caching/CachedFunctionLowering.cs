using HotPotato.Compiler.Ir;
using HotPotato.Compiler.Semantics;
using HotPotato.Syntax;

namespace HotPotato.Compiler.Caching;

internal static class CachedFunctionLowering
{
	public static List<IrFunction> Lower(Declarations declarations,
		List<SyntaxDiagnostic> diagnostics,
		CompilationCache? cache,
		CompilationCacheKeys? keys,
		bool reportRedundantBorrows)
	{
		var templates = declarations.Functions.Values.Where(function => function.IsGenericDefinition).ToArray();
		foreach (var template in templates)
			_ = new FunctionLowerer(template, declarations, diagnostics).Lower();

		var initial = declarations.Functions.Values.Where(function => !function.IsGenericDefinition).ToArray();
		if (cache is null || keys is null)
		{
			var result = initial.Select(function =>
				new FunctionLowerer(function, declarations, diagnostics, reportRedundantBorrows: reportRedundantBorrows)
					.Lower()).OfType<IrFunction>().ToList();
			LowerPending(declarations, diagnostics, result, reportRedundantBorrows);

			return result;
		}

		var lowered = new Dictionary<string, IrFunction>(StringComparer.Ordinal);
		foreach (var group in initial.GroupBy(function => function.Scope?.Source))
		{
			var functions = group.ToArray();
			var source = group.Key;
			var canCache = source is { Package: not "$sdk", };
			var identity = canCache ? CompilationCacheKeys.Identity(source!) : null;
			var key = canCache ? keys.Key(source!, functions) : null;
			if (identity is not null && key is not null &&
			    cache.Read(identity, key, [.. functions.Select(function => function.Name)],
				    templates.Length == 0 ? null : ReferencesAvailable) is { } cached)
			{
				foreach (var function in cached)
					lowered.Add(function.Name, function);

				continue;
			}

			var priorDiagnostics = diagnostics.Count;
			var artifact = functions
				.Select(function => new FunctionLowerer(function, declarations, diagnostics).Lower())
				.OfType<IrFunction>().ToArray();
			foreach (var function in artifact)
				lowered.Add(function.Name, function);

			if (identity is not null && key is not null && diagnostics.Count == priorDiagnostics &&
			    artifact.Length == functions.Length)
				cache.Write(identity, key, artifact);
		}

		// Grouping by origin must not change function or bytecode relocation order.
		List<IrFunction> resultInOrder = [.. initial.Where(function => lowered.ContainsKey(function.Name))
			.Select(function => lowered[function.Name])];
		LowerPending(declarations, diagnostics, resultInOrder, reportRedundantBorrows);

		return resultInOrder;

		// Cached callers can be reused only after every demanded specialization has been registered.
		bool ReferencesAvailable(IrFunction[] functions) =>
			functions.SelectMany(function => function.Blocks)
				.SelectMany(block => block.Instructions)
				.OfType<IrInstruction.Call>()
				.All(call => declarations.Functions.ContainsKey(call.Function));
	}

	public static void LowerPending(
		Declarations declarations,
		List<SyntaxDiagnostic> diagnostics,
		List<IrFunction> functions,
		bool reportRedundantBorrows)
	{
		while (diagnostics.Count == 0 && declarations.PendingSpecializations.TryDequeue(out var symbol))
			if (new FunctionLowerer(symbol, declarations, diagnostics,
				    reportRedundantBorrows: reportRedundantBorrows).Lower() is { } loweredFunction)
				functions.Add(loweredFunction);
	}
}
