using System.CommandLine;
using HotPotato.Tooling;

namespace HotPotato.Cli.Commands;

internal static class IrCommand
{
	public static Command Create()
	{
		var file = new Argument<string>("file") { Description = "Source file", };
		var command = new Command("ir", "Compile source to typed intermediate representation");
		command.Arguments.Add(file);
		command.SetAction(result => InspectionCommand.RunCompilation(result.GetValue(file)!, program => Console.Write(IrTextWriter.Write(program))));

		return command;
	}
}
