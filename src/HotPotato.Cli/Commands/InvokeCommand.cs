using System.CommandLine;
using System.Text.Json;
using System.Text;
using HotPotato.Cli.Deployment;

namespace HotPotato.Cli.Commands;

internal static class InvokeCommand
{
	public static Command Create()
	{
		var function = new Argument<string>("function")
		{
			Description = "Function name",
		};
		var arguments = new Argument<string[]>("arguments")
		{
			Description = "Scalar function arguments",
			Arity = ArgumentArity.ZeroOrMore,
		};
		var port = DeviceDiscovery.PortOption();
		var trace = new Option<bool>("--trace-protocol")
		{
			Description = "Print decoded protocol requests and responses",
		};
		var command = new Command("invoke", "Invoke a function in the uploaded application");
		command.Arguments.Add(function);
		command.Arguments.Add(arguments);
		command.Options.Add(port);
		command.Options.Add(trace);
		command.SetAction(result => Invoke(result.GetValue(function)!,
			result.GetValue(arguments) ?? [],
			result.GetValue(port),
			result.GetValue(trace)));

		return command;
	}

	private static int Invoke(string function, string[] arguments, string? requestedPort, bool trace)
	{
		try
		{
			using var deployment = new DeviceSession(DeviceDiscovery.SelectPort(requestedPort), trace);
			var message = deployment.Invoke(Encoding.UTF8.GetBytes(string.Join('\0', [function, .. arguments])));

			if (message.Length > 0)
			{
				Console.WriteLine(message);
			}

			return 0;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or TimeoutException
			                                  or InvalidOperationException or ArgumentException or JsonException)
		{
			CliFeedback.Error(exception.Message);

			return 1;
		}
	}
}
