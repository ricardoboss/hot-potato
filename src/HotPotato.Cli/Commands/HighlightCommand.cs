using System.CommandLine;
using Spectre.Console;

namespace HotPotato.Cli.Commands;

internal static class HighlightCommand
{
	public static Command Create()
	{
		var file = new Argument<string>("file")
		{
			HelpName = "file",
			Description = "Source file",
		};
		file.CompletionSources.Add(CompletionSources.SourcePaths);
		var command = new Command("highlight", "Print syntax-highlighted source");
		command.Arguments.Add(file);
		command.SetAction(result => InspectionCommand.RunTokens(result.GetValue(file)!,
			source => AnsiConsole.Write(new Markup(SourceHighlighter.Render(source)))));

		return command;
	}
}
