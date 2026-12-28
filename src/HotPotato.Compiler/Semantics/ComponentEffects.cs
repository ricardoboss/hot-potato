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
		var mutating = new HashSet<string>(StringComparer.Ordinal);
		var instructions = functions.ToDictionary(function => function.Name,
			function => function.Blocks.SelectMany(block => block.Instructions).ToList(),
			StringComparer.Ordinal);
		foreach (var (name, body) in instructions)
			if (body.Any(instruction => instruction is IrInstruction.StoreField))
				mutating.Add(name);

		var changed = true;

		while (changed)
		{
			changed = false;
			foreach (var (name, body) in instructions)
				if (!mutating.Contains(name) &&
				    body.OfType<IrInstruction.Call>().Any(call => mutating.Contains(call.Function)))
					changed |= mutating.Add(name);
		}

		foreach (var name in mutating)
		foreach (var attribute in declarations.Functions[name]
			         .Declaration.Children.Where(child => child.Kind == AstKind.Attributes)
			         .SelectMany(child => child.Children))
			if (attribute.Value is "Pure" or "ReadOnly")
				diagnostics.Add(new("HP2012",
					$"Function '{declarations.Functions[name].Declaration.Value}' " +
					$"violates [{attribute.Value}] by modifying component state.",
					attribute.Span));
	}
}
