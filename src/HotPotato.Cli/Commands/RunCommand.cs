using System.CommandLine;
using HotPotato.Bytecode;

namespace HotPotato.Cli.Commands;

internal static class RunCommand
{
	public static Command Create()
	{
		var file = new Argument<string>("file") { HelpName = "file", Description = "Source or compiled bytecode file", };
		file.CompletionSources.Add(CompletionSources.ProgramPaths);
		var function = new Argument<string>("function") { Description = "Function name", };
		var arguments = new Argument<string[]>("arguments") { Description = "Scalar function arguments", Arity = ArgumentArity.ZeroOrMore, };
		var command = new Command("run", "Run a Hot Potato function in the local VM");
		command.Arguments.Add(file);
		command.Arguments.Add(function);
		command.Arguments.Add(arguments);
		command.SetAction(result => Run(result.GetValue(file)!, result.GetValue(function)!, result.GetValue(arguments) ?? []));

		return command;
	}

	private static int Run(string file, string function, string[] arguments)
	{
		string? temporary = null;
		try
		{
			var image = file;
			if (!Path.GetExtension(file).Equals(".hpbc", StringComparison.OrdinalIgnoreCase))
			{
				temporary = Path.GetTempFileName();
				var status = InspectionCommand.RunCompilation(file, program => File.WriteAllBytes(temporary, BytecodeEmitter.Emit(program).Bytes));
				if (status != 0)
					return status;

				image = temporary;
			}

			var vm = BundledTool.Find("hotpotato-vm", "runtime/target/release");
			using var process = BundledTool.Start(vm, [image, function, ..arguments]);
			process.WaitForExit();

			return process.ExitCode;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or OverflowException)
		{
			CliFeedback.Error(exception.Message);

			return 1;
		}
		finally
		{
			if (temporary is not null)
				File.Delete(temporary);
		}
	}
}
