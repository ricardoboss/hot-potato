using System.CommandLine;

namespace HotPotato.Cli.Commands;

internal static class DevCommand
{
	public static Command Create()
	{
		var command = new Command("dev", "Inspect source and compiler internals");
		command.Subcommands.Add(TokenCommand.Create());
		command.Subcommands.Add(ParseCommand.Create());
		command.Subcommands.Add(AstCommand.Create());
		command.Subcommands.Add(IrCommand.Create());
		command.Subcommands.Add(HighlightCommand.Create());

		return command;
	}
}
