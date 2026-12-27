using System.CommandLine;
using HotPotato.Bytecode;
using HotPotato.Cli.Deployment;

namespace HotPotato.Cli.Commands;

internal static class UploadCommand
{
	public static Command Create()
	{
		var file = new Argument<string>("file") { Description = "Source or compiled bytecode file", };
		file.CompletionSources.Add(CompletionSources.Paths);
		var port = new Option<string>("--port") { Description = "Device serial port", Required = true, };
		port.CompletionSources.Add(CompletionSources.Ports);
		var trace = new Option<bool>("--trace-protocol") { Description = "Print decoded protocol requests and responses", };
		var command = new Command("upload", "Validate and replace the device application in RAM");
		command.Arguments.Add(file);
		command.Options.Add(port);
		command.Options.Add(trace);
		command.SetAction(result => Upload(result.GetValue(file)!, result.GetValue(port)!, result.GetValue(trace)));

		return command;
	}

	private static int Upload(string file, string port, bool trace)
	{
		try
		{
			if (Path.GetExtension(file).Equals(".hpbc", StringComparison.OrdinalIgnoreCase))
			{
				Send(port, File.ReadAllBytes(file), trace);

				return 0;
			}

			return InspectionCommand.RunCompilation(file, program => Send(port, BytecodeEmitter.Emit(program).Bytes, trace));
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or TimeoutException or InvalidOperationException or ArgumentException)
		{
			Console.Error.WriteLine(exception.Message);

			return 1;
		}
	}

	private static void Send(string port, byte[] image, bool trace)
	{
		using var deployment = new SerialDeployment(port, trace);
		Console.WriteLine(deployment.Upload(image));
	}
}
