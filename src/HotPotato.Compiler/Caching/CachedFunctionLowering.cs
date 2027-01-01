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
		if (cache is null || keys is null)
			return [.. declarations.Functions.Values.Select(function =>
				new FunctionLowerer(function, declarations, diagnostics, reportRedundantBorrows: reportRedundantBorrows)
					.Lower()).OfType<IrFunction>()];

		var lowered = new Dictionary<string, IrFunction>(StringComparer.Ordinal);
		foreach (var group in declarations.Functions.Values.GroupBy(function => function.Scope?.Source))
		{
			var functions = group.ToArray();
			var source = group.Key;
			var canCache = source is { Package: not "$sdk", };
			var identity = canCache ? CompilationCacheKeys.Identity(source!) : null;
			var key = canCache ? keys.Key(source!, functions) : null;
			if (identity is not null && key is not null &&
			    cache.Read(identity, key, [.. functions.Select(function => function.Name)]) is { } cached)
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
		return [.. declarations.Functions.Keys.Where(lowered.ContainsKey).Select(name => lowered[name])];
	}
}
