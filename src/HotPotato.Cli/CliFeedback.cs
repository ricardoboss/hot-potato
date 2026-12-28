using Spectre.Console;

namespace HotPotato.Cli;

internal static class CliFeedback
{
	private static readonly IAnsiConsole ErrorConsole =
		AnsiConsole.Create(new AnsiConsoleSettings
		{
			Out = new AnsiConsoleOutput(Console.Error),
		});

	public static void Error(string message) => WriteError(message, "red");

	public static void Warning(string message) => WriteError(message, "yellow");

	public static void Success(string message)
	{
		if (Console.IsOutputRedirected)
			Console.WriteLine(message);
		else
			AnsiConsole.MarkupLine($"[green]{Markup.Escape(message)}[/]");
	}

	public static void Watching(string file, string port)
	{
		if (Console.IsOutputRedirected)
			Console.WriteLine($"Watching {file} on {port}. Press Ctrl+C to stop.");
		else
			AnsiConsole.MarkupLine(
				$"[aqua]Watching[/] [bold]{Markup.Escape(file)}[/] " +
				$"on [aqua]{Markup.Escape(port)}[/]. [dim]Press Ctrl+C to stop.[/]");
	}

	public static void Trace(string direction, string message, string color, long? elapsed = null)
	{
		var timing = elapsed is { } milliseconds ? $" · {milliseconds} ms" : "";
		if (Console.IsErrorRedirected)
			Console.Error.WriteLine($"{direction} {message}{timing}");
		else
			ErrorConsole.MarkupLine($"[{color}]{direction}[/] {Markup.Escape(message)}[dim]{timing}[/]");
	}

	private static void WriteError(string message, string color)
	{
		if (Console.IsErrorRedirected)
			Console.Error.WriteLine(message);
		else
			ErrorConsole.MarkupLine($"[{color}]{Markup.Escape(message)}[/]");
	}
}
