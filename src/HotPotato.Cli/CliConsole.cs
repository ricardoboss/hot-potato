using Spectre.Console;

namespace HotPotato.Cli;

internal static class CliConsole
{
	public static void ConfigureStandardOutput()
	{
		if (Console.IsOutputRedirected)
			AnsiConsole.Console = Create(Console.Out, true);
	}

	public static IAnsiConsole CreateError() => Create(Console.Error, Console.IsErrorRedirected);

	private static IAnsiConsole Create(TextWriter writer, bool redirected) => AnsiConsole.Create(new()
	{
		Out = new AnsiConsoleOutput(writer),
		Ansi = redirected ? AnsiSupport.No : AnsiSupport.Detect,
		Enrichment = new()
		{
			UseDefaultEnrichers = !redirected,
		},
	});
}
