using HotPotato.Compiler.Ir;
using HotPotato.Compiler.Semantics;
using HotPotato.Syntax;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler;

public sealed class CompilerService
{
	public CompilationResult Compile(string text, string? path = null) =>
		Compile(new HotPotatoParserService().Parse(text, path));

	public CompilationResult Compile(ParseResult parsed) => CompileCore([(parsed, null)]);

	public CompilationResult Compile(IReadOnlyList<ProjectSource> sources)
	{
		var parser = new HotPotatoParserService();
		return CompileCore([.. sources.Select(source => (parser.Parse(source.Source.Text, source.Source.Path), (ProjectSource?)source))]);
	}

	private static CompilationResult CompileCore(IReadOnlyList<(ParseResult Parsed, ProjectSource? Project)> units)
	{
		var source = units.Count == 0 ? new SourceText("") : units[0].Parsed.Source;
		var diagnostics = units.SelectMany(unit => unit.Parsed.Diagnostics).ToList();
		var declarations = new Declarations(diagnostics);
		foreach (var (parsed, project) in units)
			if (AstBuilder.Build(parsed) is { } ast)
				declarations.Collect(ast, project);

		declarations.ValidateImports();

		if (diagnostics.Count != 0)
			return new(source, null, diagnostics);

		var functions = new List<IrFunction>();
		foreach (var function in declarations.Functions.Values)
			if (new FunctionLowerer(function, declarations, diagnostics).Lower() is { } lowered)
				functions.Add(lowered);

		var initializers = new Dictionary<string, IrFunction>(StringComparer.Ordinal);
		foreach (var global in declarations.Globals.Values)
		{
			var expression = global.Initializer;
			var body = new AstNode(AstKind.Block, expression.Span, null, [new(AstKind.Return, expression.Span, null, [expression])]);
			var symbol = new FunctionSymbol($"$constant:{global.Name}", global.Type, [], global.Declaration, body, global.Scope);
			if (new FunctionLowerer(symbol, declarations, diagnostics).Lower() is { } initializer)
				initializers.Add(global.Name, initializer);
		}

		if (diagnostics.Count != 0)
			return new(source, null, diagnostics);

		var evaluator = new ConstantEvaluator(functions, initializers);
		var globals = evaluator.Evaluate(diagnostics);

		return diagnostics.Count == 0
			? new(source, new(functions, globals), diagnostics)
			: new(source, null, diagnostics);
	}
}
