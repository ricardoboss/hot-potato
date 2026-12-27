using HotPotato.Compiler.Ir;
using HotPotato.Compiler.Semantics;
using HotPotato.Syntax;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler;

public sealed class CompilerService
{
	public CompilationResult Compile(string text, string? path = null) =>
		Compile(new HotPotatoParserService().Parse(text, path));

	public CompilationResult Compile(ParseResult parsed)
	{
		var diagnostics = new List<SyntaxDiagnostic>(parsed.Diagnostics);
		var ast = AstBuilder.Build(parsed);
		if (ast is null)
			return new(parsed.Source, null, diagnostics);

		var declarations = new Declarations(diagnostics);
		declarations.Collect(ast);
		if (diagnostics.Count != 0)
			return new(parsed.Source, null, diagnostics);

		var functions = new List<IrFunction>();
		foreach (var function in declarations.Functions.Values)
			if (new FunctionLowerer(function, declarations, diagnostics).Lower() is { } lowered)
				functions.Add(lowered);

		var initializers = new Dictionary<string, IrFunction>(StringComparer.Ordinal);
		foreach (var global in declarations.Globals.Values)
		{
			var expression = global.Initializer;
			var body = new AstNode(AstKind.Block, expression.Span, null, [new(AstKind.Return, expression.Span, null, [expression,]),]);
			var symbol = new FunctionSymbol($"$constant:{global.Name}", global.Type, [], global.Declaration, body);
			if (new FunctionLowerer(symbol, declarations, diagnostics).Lower() is { } initializer)
				initializers.Add(global.Name, initializer);
		}

		if (diagnostics.Count != 0)
			return new(parsed.Source, null, diagnostics);

		var evaluator = new ConstantEvaluator(functions, initializers);
		var globals = evaluator.Evaluate(diagnostics);

		return diagnostics.Count == 0
			? new(parsed.Source, new(functions, globals), diagnostics)
			: new(parsed.Source, null, diagnostics);
	}
}
