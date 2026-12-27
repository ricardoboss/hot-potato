using System.CommandLine;
using System.Text.Json;
using HotPotato.Bytecode;
using HotPotato.Cli.Deployment;

namespace HotPotato.Cli.Commands;

internal static class UploadCommand
{
	public static Command Create()
	{
		var file = new Argument<string>("file") { HelpName = "file", Description = "Source or compiled bytecode file", };
		file.CompletionSources.Add(CompletionSources.ProgramPaths);
		var port = DeviceDiscovery.PortOption();
		var trace = new Option<bool>("--trace-protocol") { Description = "Print decoded protocol requests and responses", };
		var command = new Command("upload", "Validate and replace the device application in RAM");
		command.Arguments.Add(file);
		command.Options.Add(port);
		command.Options.Add(trace);
		command.SetAction(result => Upload(result.GetValue(file)!, result.GetValue(port), result.GetValue(trace)));

		return command;
	}

	private static int Upload(string file, string? requestedPort, bool trace)
	{
		try
		{
			if (Path.GetExtension(file).Equals(".hpbc", StringComparison.OrdinalIgnoreCase))
			{
				Send(DeviceDiscovery.SelectPort(requestedPort), File.ReadAllBytes(file), trace);

				return 0;
			}

			return InspectionCommand.RunCompilation(file, program => Send(DeviceDiscovery.SelectPort(requestedPort), BytecodeEmitter.Emit(program).Bytes, trace));
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or TimeoutException or InvalidOperationException or ArgumentException or JsonException)
		{
			CliFeedback.Error(exception.Message);

			return 1;
		}
	}

	private static void Send(string port, byte[] image, bool trace)
	{
		using var deployment = new SerialDeployment(port, trace);
		CliFeedback.Success(deployment.Upload(image));
	}
}
