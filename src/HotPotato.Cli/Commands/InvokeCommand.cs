using System.CommandLine;
using System.Text;
using HotPotato.Cli.Deployment;

namespace HotPotato.Cli.Commands;

internal static class InvokeCommand
{
	public static Command Create()
	{
		var function = new Argument<string>("function") { Description = "Function name", };
		var arguments = new Argument<string[]>("arguments") { Description = "Scalar function arguments", Arity = ArgumentArity.ZeroOrMore, };
		var port = new Option<string>("--port") { Description = "Device serial port", Required = true, };
		port.CompletionSources.Add(CompletionSources.Ports);
		var trace = new Option<bool>("--trace-protocol") { Description = "Print decoded protocol requests and responses", };
		var command = new Command("invoke", "Invoke a function in the uploaded application");
		command.Arguments.Add(function);
		command.Arguments.Add(arguments);
		command.Options.Add(port);
		command.Options.Add(trace);
		command.SetAction(result => Invoke(result.GetValue(function)!, result.GetValue(arguments) ?? [], result.GetValue(port)!, result.GetValue(trace)));

		return command;
	}

	private static int Invoke(string function, string[] arguments, string port, bool trace)
	{
		try
		{
			using var deployment = new SerialDeployment(port, trace);
			var message = deployment.Request(2, Encoding.UTF8.GetBytes(string.Join('\0', [function, ..arguments])));

			if (message.Length > 0)
			{
				Console.WriteLine(message);
			}

			return 0;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or TimeoutException or InvalidOperationException or ArgumentException)
		{
			Console.Error.WriteLine(exception.Message);

			return 1;
		}
	}
}
