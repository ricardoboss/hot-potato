using System.CommandLine;
using HotPotato.Tooling;

namespace HotPotato.Cli.Commands;

internal static class IrCommand
{
	public static Command Create()
	{
		var file = new Argument<string>("file")
		{
			HelpName = "file",
			Description = "Source file",
		};
		file.CompletionSources.Add(CompletionSources.SourcePaths);
		var target = TargetOption.Create();
		var command = new Command("ir", "Compile source to typed intermediate representation");
		command.Arguments.Add(file);
		command.Options.Add(target);
		command.SetAction(result =>
			InspectionCommand.RunCompilation(result.GetValue(file)!,
				program => Console.Write(IrTextWriter.Write(program)),
				result.GetValue(target)));

		return command;
	}
}
