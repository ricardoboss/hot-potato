using System.CommandLine;
using System.Text.Json;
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
		var file = new Argument<string>("file") { HelpName = "file", Description = "Source file to watch", };
		file.CompletionSources.Add(CompletionSources.SourcePaths);
		var port = DeviceDiscovery.PortOption();
		var function = new Option<string?>("--invoke") { Description = "Function to invoke after a successful upload", };
		var arguments = new Option<string[]>("--arg") { Description = "Arguments for the function (repeat for multiple values)", Arity = ArgumentArity.ZeroOrMore, };
		var full = new Option<bool>("--full") { Description = "Send the complete image on each successful build", };
		var trace = new Option<bool>("--trace-protocol") { Description = "Print decoded protocol requests and responses", };
		var command = new Command("watch", "Compile and safely replace a device application on save");
		command.Arguments.Add(file);
		command.Options.Add(port);
		command.Options.Add(trace);
		command.Options.Add(full);
		command.Options.Add(function);
		command.Options.Add(arguments);
		command.SetAction((result, cancellationToken) => Watch(result.GetValue(file)!, result.GetValue(port), result.GetValue(function), result.GetValue(arguments) ?? [], result.GetValue(trace), result.GetValue(full), cancellationToken));

		return command;
	}

	private static async Task<int> Watch(string file, string? requestedPort, string? function, string[] arguments, bool trace, bool full, CancellationToken cancellationToken)
	{
		if (!File.Exists(file) || !Path.GetExtension(file).Equals(".hp", StringComparison.OrdinalIgnoreCase))
		{
			CliFeedback.Error("Watch requires an existing .hp source file.");

			return 1;
		}

		if (function is null && arguments.Length > 0)
		{
			CliFeedback.Error("--arg requires --invoke.");

			return 1;
		}

		string port;
		try
		{
			port = DeviceDiscovery.SelectPort(requestedPort);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or JsonException)
		{
			CliFeedback.Error(exception.Message);

			return 1;
		}

		DeviceSession? deployment = null;
		var disconnected = false;
		using var watchStop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		CliFeedback.Watching(file, port);
		try
		{
			await foreach (var source in SourceWatcher.Watch(file, TimeSpan.FromMilliseconds(100), watchStop.Token))
			{
				try
				{
					var stopwatch = Stopwatch.StartNew();
					var status = InspectionCommand.RunCompilation(file, source, program =>
					{
						var bytes = BytecodeEmitter.Emit(program).Bytes;
						deployment ??= new(port, trace, watch: true, onDisconnect: () =>
						{
							disconnected = true;
							watchStop.Cancel();
						});
						CliFeedback.Success($"{deployment.Upload(bytes, full)} ({stopwatch.ElapsedMilliseconds} ms compile + upload)");
						if (function is not null)
						{
							var result = deployment.Invoke(Encoding.UTF8.GetBytes(string.Join('\0', [function, ..arguments])));
							if (result.Length > 0)
								Console.WriteLine(result);
						}
					});
					if (status != 0)
						CliFeedback.Warning("Compilation failed; the previous application is unchanged.");
				}
				catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or TimeoutException or InvalidOperationException or ArgumentException or OverflowException)
				{
					CliFeedback.Error(exception.Message);
					deployment?.Dispose();
					deployment = null;
				}
			}
		}
		catch (OperationCanceledException) when (watchStop.IsCancellationRequested)
		{
			// A normal stop releases the serial connection.
		}
		finally
		{
			deployment?.Dispose();
		}

		return disconnected ? 1 : 0;
	}
}
