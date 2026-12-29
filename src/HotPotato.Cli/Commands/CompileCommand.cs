using System.CommandLine;
using HotPotato.Bytecode;

namespace HotPotato.Cli.Commands;

internal static class CompileCommand
{
	public static Command Create()
	{
		var file = new Argument<string>("file")
		{
			HelpName = "file",
			Description = "Source file",
		};
		file.CompletionSources.Add(CompletionSources.SourcePaths);
		var output = new Option<string?>("--output")
		{
			Description = "Bytecode output path (defaults to the source name with .hpbc extension)",
		};
		output.CompletionSources.Add(CompletionSources.BytecodePaths);
		var target = TargetOption.Create();
		var command = new Command("compile", "Compile source to executable bytecode");
		command.Arguments.Add(file);
		command.Options.Add(output);
		command.Options.Add(target);
		command.SetAction(result => Compile(result.GetValue(file)!, result.GetValue(output), result.GetValue(target)));

		return command;
	}

	private static int Compile(string file, string? output, string? target)
	{
		try
		{
			var destination = output ?? Path.ChangeExtension(file, ".hpbc");

			if (Path.GetFullPath(file)
			    .Equals(Path.GetFullPath(destination),
				    OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
			{
				CliFeedback.Error("The bytecode output must not overwrite the source file.");

				return 1;
			}

			return InspectionCommand.RunCompilation(file,
				program =>
				{
					var image = BytecodeEmitter.Emit(program);
					File.WriteAllBytes(destination, image.Bytes);
					CliFeedback.Success($"{destination} ({image.Bytes.Length} bytes)");
				},
				target);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or OverflowException)
		{
			CliFeedback.Error(exception.Message);

			return 1;
		}
	}
}
