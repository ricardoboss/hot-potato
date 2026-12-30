using System.CommandLine;
using HotPotato.Bytecode;
using HotPotato.Projects;

namespace HotPotato.Cli.Commands;

internal static class RunCommand
{
	public static Command Create()
	{
		var file = new Argument<string>("project-or-file")
		{
			HelpName = "project-or-file",
			Description = "Source, bytecode file or project",
		};
		file.CompletionSources.Add(CompletionSources.ProgramPaths);
		var function = new Argument<string?>("function")
		{
			Description = "Function name",
			Arity = ArgumentArity.ZeroOrOne,
		};
		var arguments = new Argument<string[]>("arguments")
		{
			Description = "Scalar function arguments",
			Arity = ArgumentArity.ZeroOrMore,
		};
		var target = TargetOption.Create();
		var command = new Command("run", "Run a Hot Potato function in the local VM");
		command.Arguments.Add(file);
		command.Arguments.Add(function);
		command.Arguments.Add(arguments);
		command.Options.Add(target);
		command.SetAction(result =>
			Run(result.GetValue(file)!,
				result.GetValue(function),
				result.GetValue(arguments) ?? [],
				result.GetValue(target)));

		return command;
	}

	private static int Run(string file, string? function, string[] arguments, string? target)
	{
		if (!ProjectManifest.IsProjectInput(file) &&
		    !new[]
		    {
			    ".hp", ".hpbc"
		    }.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase) &&
		    File.Exists(ProjectManifest.FileName))
		{
			arguments = function is null ? arguments : [function, .. arguments];
			function = file;
			file = ".";
		}

		if (function is null)
		{
			CliFeedback.Error("Specify a function to run.");

			return 1;
		}

		string? temporary = null;

		try
		{
			var image = file;

			if (!Path.GetExtension(file).Equals(".hpbc", StringComparison.OrdinalIgnoreCase))
			{
				temporary = Path.GetTempFileName();
				var status = InspectionCommand.RunProgram(file,
					program => File.WriteAllBytes(temporary, BytecodeEmitter.Emit(program).Bytes),
					target);

				if (status != 0)
					return status;

				image = temporary;
			}

			var vm = BundledTool.Find("hotpotato-vm", "runtime/target/release");
			using var process = BundledTool.Start(vm, [image, function, .. arguments]);
			process.WaitForExit();

			return process.ExitCode;
		}
		catch (Exception exception) when (exception is ProjectException or IOException or UnauthorizedAccessException
			                                  or InvalidOperationException or OverflowException)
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
