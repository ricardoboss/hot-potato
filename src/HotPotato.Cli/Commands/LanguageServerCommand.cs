using System.CommandLine;
using HotPotato.Cli.LanguageServer;

namespace HotPotato.Cli.Commands;

internal static class LanguageServerCommand
{
	public static Command Create()
	{
		var command = new Command("lsp", "Run the Hot Potato language server over standard input and output");
		command.SetAction(_ => new Server(Console.OpenStandardInput(), Console.OpenStandardOutput()).Run());

		return command;
	}
}
