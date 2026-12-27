using System.CommandLine;
using System.Diagnostics;
using System.Text;
using HotPotato.Bytecode;
using HotPotato.Cli.Deployment;
using HotPotato.Tooling;

namespace HotPotato.Cli.Commands;

internal static class WatchCommand
{
	public static Command Create()
	{
		var file = new Argument<string>("file") { Description = "Source file to watch", };
		var port = new Option<string>("--port") { Description = "Device serial port", Required = true, };
		var function = new Option<string?>("--invoke") { Description = "Function to invoke after a successful upload", };
		var arguments = new Option<string[]>("--arg") { Description = "Arguments for the function (repeat for multiple values)", Arity = ArgumentArity.ZeroOrMore, };
		var command = new Command("watch", "Compile and safely replace a device application on save");
		command.Arguments.Add(file);
		command.Options.Add(port);
		command.Options.Add(function);
		command.Options.Add(arguments);
		command.SetAction((result, cancellationToken) => Watch(result.GetValue(file)!, result.GetValue(port)!, result.GetValue(function), result.GetValue(arguments) ?? [], cancellationToken));

		return command;
	}

	private static async Task<int> Watch(string file, string port, string? function, string[] arguments, CancellationToken cancellationToken)
	{
		if (!File.Exists(file) || !Path.GetExtension(file).Equals(".hp", StringComparison.OrdinalIgnoreCase))
		{
			Console.Error.WriteLine("Watch requires an existing .hp source file.");

			return 1;
		}

		if (function is null && arguments.Length > 0)
		{
			Console.Error.WriteLine("--arg requires --invoke.");

			return 1;
		}

		SerialDeployment? deployment = null;
		Console.WriteLine($"Watching {file} on {port}. Press Ctrl+C to stop.");
		try
		{
			await foreach (var source in SourceWatcher.Watch(file, TimeSpan.FromMilliseconds(100), cancellationToken))
			{
				try
				{
					var stopwatch = Stopwatch.StartNew();
					var status = InspectionCommand.RunCompilation(file, source, program =>
					{
						var bytes = BytecodeEmitter.Emit(program).Bytes;
						deployment ??= new(port);
						Console.WriteLine($"{deployment.Request(1, bytes)} ({stopwatch.ElapsedMilliseconds} ms compile + upload)");
						if (function is not null)
						{
							var result = deployment.Request(2, Encoding.UTF8.GetBytes(string.Join('\0', [function, ..arguments])));
							if (result.Length > 0)
								Console.WriteLine(result);
						}
					});
					if (status != 0)
						Console.Error.WriteLine("Compilation failed; the previous application is unchanged.");
				}
				catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or TimeoutException or InvalidOperationException or ArgumentException or OverflowException)
				{
					Console.Error.WriteLine(exception.Message);
					deployment?.Dispose();
					deployment = null;
				}
			}
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			// A normal stop releases the serial connection.
		}
		finally
		{
			deployment?.Dispose();
		}

		return 0;
	}
}
