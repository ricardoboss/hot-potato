using HotPotato.Compiler;
using HotPotato.Compiler.Ir;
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

	public static int RunCompilation(string file, Action<IrProgram> inspect)
	{
		if (ReadSource(file) is not { } text)
			return 1;

		return RunCompilation(file, text, inspect);
	}

	public static int RunCompilation(string file, string text, Action<IrProgram> inspect)
	{
		var result = new CompilerService().Compile(text, file);
		if (result.Succeeded && result.Program is { } program)
			inspect(program);

		return Report(result.Source, result.Diagnostics);
	}

	private static string? ReadSource(string file)
	{
		try
		{
			return File.ReadAllText(file);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			Console.Error.WriteLine(exception.Message);

			return null;
		}
	}

	private static int Report(SourceText source, IReadOnlyList<SyntaxDiagnostic> diagnostics)
	{
		var console = AnsiConsole.Create(new AnsiConsoleSettings { Out = new AnsiConsoleOutput(Console.Error), });
		foreach (var diagnostic in diagnostics)
			DiagnosticRenderer.Write(console, source, diagnostic);

		return diagnostics.Count == 0 ? 0 : 1;
	}
}
