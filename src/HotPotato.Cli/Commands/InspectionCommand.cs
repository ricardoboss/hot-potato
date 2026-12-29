using HotPotato.Compiler;
using HotPotato.Compiler.Caching;
using HotPotato.Projects;
using HotPotato.Compiler.Ir;
using HotPotato.Compiler.Types;
using HotPotato.Syntax;
using Spectre.Console;

namespace HotPotato.Cli.Commands;

internal static class InspectionCommand
{
	public static int Run(string file, Action<ParseResult> inspect)
	{
		if (ReadSource(file) is not { } text)
			return 1;
		var result = new HotPotatoParserService().Parse(text, file);
		inspect(result);

		return Report(result.Source, result.Diagnostics);
	}

	public static int RunTokens(string file, Action<TokenizationResult> inspect)
	{
		if (ReadSource(file) is not { } text)
			return 1;
		var result = new HotPotatoParserService().Tokenize(text, file);
		inspect(result);

		return Report(result.Source, result.Diagnostics);
	}

	public static int RunCompilation(string file, Action<IrProgram> inspect, string? target = null)
	{
		if (ReadSource(file) is not { } text)
			return 1;

		return RunCompilation(file, text, inspect, target);
	}

	public static int RunCompilation(string file, string text, Action<IrProgram> inspect, string? target = null)
	{
		var result = new CompilerService(target).Compile(text, file);
		if (result is { Succeeded: true, Program: { } program, })
			inspect(program);

		return Report(result.Source, result.Diagnostics);
	}

	public static int RunProgram(string input, Action<IrProgram> inspect, string? target = null)
	{
		if (!ProjectManifest.IsProjectInput(input))
			return RunCompilation(input, inspect, target);

		var graph = new ProjectResolver().Restore(input);

		if (!graph.Root.IsApplication)
			throw new ProjectException("Only application projects can be run or uploaded.");

		return RunProject(graph, inspect, target);
	}

	public static int RunProject(ProjectGraph graph, Action<IrProgram> inspect, string? target = null)
	{
		return RunProject(graph.ReadSources(),
			inspect,
			graph.Root.ResourceLimits,
			new CompilationCache(Path.Combine(graph.Root.Directory, "build", "cache", "ir")),
			graph.ResolveTarget(target));
	}

	public static int RunProject(
		IReadOnlyList<ProjectSource> sources,
		Action<IrProgram> inspect,
		IReadOnlyDictionary<ApplicationResourceLimit, uint>? limits = null,
		CompilationCache? cache = null,
		string? target = null)
	{
		var result = new CompilerService(target).Compile(sources, limits, cache);

		var console = AnsiConsole.Create(new AnsiConsoleSettings
		{
			Out = new AnsiConsoleOutput(Console.Error),
		});

		foreach (var diagnostic in result.Diagnostics)
		{
			var source = sources.FirstOrDefault(unit => unit.Source.Path == diagnostic.Span.Path)?.Source ??
			             result.Source;
			DiagnosticRenderer.Write(console, source, diagnostic);
		}

		if (result is { Succeeded: true, Program: { } program, })
			inspect(program);

		return result.Succeeded ? 0 : 1;
	}

	private static string? ReadSource(string file)
	{
		try
		{
			return File.ReadAllText(file);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			CliFeedback.Error(exception.Message);

			return null;
		}
	}

	private static int Report(SourceText source, IReadOnlyList<SyntaxDiagnostic> diagnostics)
	{
		var console = AnsiConsole.Create(new AnsiConsoleSettings
		{
			Out = new AnsiConsoleOutput(Console.Error),
		});
		foreach (var diagnostic in diagnostics)
			DiagnosticRenderer.Write(console, source, diagnostic);

		return diagnostics.All(diagnostic => diagnostic.IsWarning) ? 0 : 1;
	}
}
