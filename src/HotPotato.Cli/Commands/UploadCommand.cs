using System.CommandLine;
using HotPotato.Bytecode;
using HotPotato.Cli.Deployment;

namespace HotPotato.Cli.Commands;

internal static class UploadCommand
{
	public static Command Create()
	{
		var file = new Argument<string>("file") { Description = "Source or compiled bytecode file", };
		var port = new Option<string>("--port") { Description = "Device serial port", Required = true, };
		var command = new Command("upload", "Validate and replace the device application in RAM");
		command.Arguments.Add(file);
		command.Options.Add(port);
		command.SetAction(result => Upload(result.GetValue(file)!, result.GetValue(port)!));

		return command;
	}

	private static int Upload(string file, string port)
	{
		try
		{
			if (Path.GetExtension(file).Equals(".hpbc", StringComparison.OrdinalIgnoreCase))
			{
				Send(port, File.ReadAllBytes(file));

				return 0;
			}

			return InspectionCommand.RunCompilation(file, program => Send(port, BytecodeEmitter.Emit(program).Bytes));
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or TimeoutException or InvalidOperationException or ArgumentException)
		{
			Console.Error.WriteLine(exception.Message);

			return 1;
		}
	}

	private static void Send(string port, byte[] image)
	{
		using var deployment = new SerialDeployment(port);
		Console.WriteLine(deployment.Request(1, image));
	}
}
