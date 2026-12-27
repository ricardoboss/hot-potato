using System.CommandLine;
using HotPotato.Cli.Commands;

namespace HotPotato.Cli;

internal static class CliApplication
{
	public static RootCommand Create()
	{
		var root = new RootCommand("Hot Potato development tools");
		root.Subcommands.Add(TokenCommand.Create());
		root.Subcommands.Add(ParseCommand.Create());
		root.Subcommands.Add(AstCommand.Create());
		root.Subcommands.Add(IrCommand.Create());
		root.Subcommands.Add(CompileCommand.Create());
		root.Subcommands.Add(RunCommand.Create());
		root.Subcommands.Add(DeviceCommand.Create());
		root.Subcommands.Add(UploadCommand.Create());
		root.Subcommands.Add(WatchCommand.Create());
		root.Subcommands.Add(InvokeCommand.Create());
		root.Subcommands.Add(HighlightCommand.Create());
		root.Subcommands.Add(FormatCommand.Create());

		return root;
	}
}
