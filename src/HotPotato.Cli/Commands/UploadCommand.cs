using System.CommandLine;
using System.Text.Json;
using HotPotato.Bytecode;
using HotPotato.Projects;
using HotPotato.Cli.Deployment;

namespace HotPotato.Cli.Commands;

internal static class UploadCommand
{
	public static Command Create()
	{
		var file = new Argument<string>("project-or-file")
		{
			HelpName = "project-or-file",
			Description = "Source, bytecode file or project",
			Arity = ArgumentArity.ZeroOrOne,
			DefaultValueFactory = _ => ".",
		};
		file.CompletionSources.Add(CompletionSources.ProgramPaths);
		var port = DeviceDiscovery.PortOption();
		var full = new Option<bool>("--full")
		{
			Description = "Send the complete image",
		};
		var restart = new Option<bool>("--restart")
		{
			Description = "Restart the application and reset its state",
		};
		var trace = new Option<bool>("--trace-protocol")
		{
			Description = "Print decoded protocol requests and responses",
		};
		var target = TargetOption.Create();
		var command = new Command("upload", "Validate and replace the device application in RAM");
		command.Arguments.Add(file);
		command.Options.Add(port);
		command.Options.Add(trace);
		command.Options.Add(full);
		command.Options.Add(restart);
		command.Options.Add(target);
		command.SetAction(result => Upload(result.GetValue(file)!,
			result.GetValue(port),
			result.GetValue(trace),
			result.GetValue(full),
			result.GetValue(restart),
			result.GetValue(target)));

		return command;
	}

	private static int Upload(string file, string? requestedPort, bool trace, bool full, bool restart, string? target)
	{
		try
		{
			if (Path.GetExtension(file).Equals(".hpbc", StringComparison.OrdinalIgnoreCase))
			{
				Send(DeviceDiscovery.SelectPort(requestedPort), File.ReadAllBytes(file), trace, full, restart);

				return 0;
			}

			return InspectionCommand.RunProgram(file,
				program => Send(DeviceDiscovery.SelectPort(requestedPort),
					BytecodeEmitter.EmitApplication(program).Bytes,
					trace,
					full,
					restart),
				target);
		}
		catch (Exception exception) when (exception is ProjectException or IOException or UnauthorizedAccessException
			                                  or TimeoutException or InvalidOperationException or ArgumentException
			                                  or JsonException)
		{
			CliFeedback.Error(exception.Message);

			return 1;
		}
	}

	private static void Send(string port, byte[] image, bool trace, bool full, bool restart)
	{
		using var deployment = new DeviceSession(port, trace);
		CliFeedback.Success(deployment.Upload(image, full, restart));
	}
}
