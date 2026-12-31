using System.CommandLine;
using System.Text.Json;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using HotPotato.Bytecode;
using HotPotato.Cli.Deployment;
using HotPotato.Compiler;
using HotPotato.Compiler.Caching;
using HotPotato.Compiler.Ir;
using HotPotato.Compiler.Types;
using HotPotato.Projects;
using HotPotato.Tooling;
using Spectre.Console;

namespace HotPotato.Cli.Commands;

internal static class WatchCommand
{
	public static Command Create()
	{
		var file = new Argument<string>("project-or-file")
		{
			HelpName = "project-or-file",
			Description = "Source file or project to watch",
			Arity = ArgumentArity.ZeroOrOne,
			DefaultValueFactory = _ => ".",
		};
		file.CompletionSources.Add(CompletionSources.WatchPaths);
		var port = DeviceDiscovery.PortOption();
		var function = new Option<string?>("--invoke")
		{
			Description = "Function to invoke after a successful upload",
		};
		var arguments = new Option<string[]>("--arg")
		{
			Description = "Arguments for the function (repeat for multiple values)",
			Arity = ArgumentArity.ZeroOrMore,
		};
		var full = new Option<bool>("--full")
		{
			Description = "Send the complete image on each successful build",
		};
		var restart = new Option<bool>("--restart")
		{
			Description = "Reinitialize application state on every successful build",
		};
		var trace = new Option<bool>("--trace-protocol")
		{
			Description = "Print decoded protocol requests and responses",
		};
		var deviceOnly = new Option<bool>("--device-only")
		{
			Description = "Watch device diagnostics without compiling or uploading an application",
		};
		var target = TargetOption.Create();
		var command = new Command("watch", "Compile and safely replace a device application on save");
		command.Arguments.Add(file);
		command.Options.Add(port);
		command.Options.Add(trace);
		command.Options.Add(deviceOnly);
		command.Options.Add(full);
		command.Options.Add(restart);
		command.Options.Add(target);
		command.Options.Add(function);
		command.Options.Add(arguments);
		command.SetAction((result, cancellationToken) =>
		{
			if (result.GetValue(deviceOnly))
			{
				if (result.GetValue(file) != "." ||
				    result.GetValue(full) ||
				    result.GetValue(restart) ||
				    result.GetValue(target) is not null ||
				    result.GetValue(function) is not null ||
				    result.GetValue(arguments) is { Length: > 0 })
				{
					CliFeedback.Error("--device-only cannot be combined with a source or upload options.");

					return Task.FromResult(1);
				}

				return WatchDevice(result.GetValue(port), result.GetValue(trace), cancellationToken);
			}

			return Watch(result.GetValue(file)!,
				result.GetValue(port),
				result.GetValue(function),
				result.GetValue(arguments) ?? [],
				result.GetValue(trace),
				result.GetValue(full),
				result.GetValue(restart),
				result.GetValue(target),
				cancellationToken);
		});

		return command;
	}

	private static async Task<int> WatchDevice(string? requestedPort, bool trace, CancellationToken cancellationToken)
	{
		using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		var disconnected = false;

		try
		{
			var port = DeviceDiscovery.SelectPort(requestedPort);
			using var session = new DeviceSession(port,
				trace,
				watch: true,
				onDisconnect: () =>
				{
					disconnected = true;
					// ReSharper disable once AccessToDisposedClosure
					stop.Cancel();
				});
			CliFeedback.Watching("device", port);
			var details = session.Inspect();

			if (!trace)
				CliFeedback.Success(details);

			await Task.Delay(Timeout.InfiniteTimeSpan, stop.Token);
		}
		catch (OperationCanceledException) when (stop.IsCancellationRequested)
		{
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
		                                  or TimeoutException or InvalidOperationException)
		{
			CliFeedback.Error(exception.Message);

			return 1;
		}

		return disconnected ? 1 : 0;
	}

	private static bool SameSources(IReadOnlyList<ProjectSource> previous, IReadOnlyList<ProjectSource> current) =>
		previous.Count == current.Count &&
		previous.Zip(current)
			.All(pair =>
				pair.First.Source.Path == pair.Second.Source.Path &&
				pair.First.Source.Text == pair.Second.Source.Text &&
				pair.First.Package == pair.Second.Package &&
				pair.First.Namespace == pair.Second.Namespace &&
				pair.First.RelativePath == pair.Second.RelativePath &&
				pair.First.Dependencies.SetEquals(pair.Second.Dependencies));

	private static async Task<int> Watch(string file,
		string? requestedPort,
		string? function,
		string[] arguments,
		bool trace,
		bool full,
		bool restart,
		string? requestedTarget,
		CancellationToken cancellationToken)
	{
		var project = ProjectManifest.IsProjectInput(file);

		if (!project &&
		    (!File.Exists(file) || !Path.GetExtension(file).Equals(".hp", StringComparison.OrdinalIgnoreCase)))
		{
			CliFeedback.Error("Watch requires a source file or project.");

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
			if (project && !ProjectManifest.Load(file).IsApplication)
				throw new ProjectException("Only application projects can be uploaded.");
			port = DeviceDiscovery.SelectPort(requestedPort);
		}
		catch (Exception exception) when (exception is ProjectException or IOException or UnauthorizedAccessException
			                                  or InvalidOperationException or JsonException)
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
			if (project)
			{
				using var watcher = new ProjectWatcher(file);
				CompilationCache? cache = null;
				IReadOnlyList<ProjectSource>? previous = null;
				string? previousTarget = null;
				string? previousSdk = null;
				IReadOnlyDictionary<ApplicationResourceLimit, uint>? previousLimits = null;
				await foreach (var _ in watcher.Watch(TimeSpan.FromMilliseconds(100), watchStop.Token))
					Rebuild(action =>
					{
						var graph = new ProjectResolver().Restore(file);
						// ReSharper disable once AccessToDisposedClosure
						watcher.Update(graph);

						if (!graph.Root.IsApplication)
							throw new ProjectException("Only application projects can be uploaded.");
						var sources = graph.ReadSources();
						var target = graph.ResolveTarget(requestedTarget);

						if (previous is not null &&
						    SameSources(previous, sources) &&
						    previousTarget == target &&
						    previousSdk == graph.Sdk.Hash &&
						    previousLimits is not null &&
						    previousLimits.Count == graph.Root.ResourceLimits.Count &&
						    previousLimits.All(pair => graph.Root.ResourceLimits.TryGetValue(pair.Key, out var value) &&
						                               pair.Value == value))
							return 0;

						previous = sources;
						previousTarget = target;
						previousSdk = graph.Sdk.Hash;
						previousLimits = graph.Root.ResourceLimits;

						cache ??= new(Path.Combine(graph.Root.Directory, "build", "cache", "ir"));

						return InspectionCommand.RunProject(
					sources,
					action,
					graph.Root.ResourceLimits,
					cache,
					target,
					graph.Sdk);
					});
			}
			else
				await foreach (var source in SourceWatcher.Watch(file, TimeSpan.FromMilliseconds(100), watchStop.Token))
					Rebuild(action => InspectionCommand.RunCompilation(file, source, action, requestedTarget));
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

		[SuppressMessage("ReSharper", "AccessToDisposedClosure")]
		void Rebuild(Func<Action<IrProgram>, int> compile)
		{
			try
			{
				var stopwatch = Stopwatch.StartNew();
				var status = compile(program =>
				{
					if (!program.Functions.Any(f => f.EntryPoint))
						throw new ProjectException(BytecodeEmitter.MissingEntryPoint);

					var bytes = BytecodeEmitter.EmitApplication(program).Bytes;
					// ReSharper disable once AccessToModifiedClosure
					deployment ??= new(port,
						trace,
						watch: true,
						onDisconnect: () =>
						{
							disconnected = true;
							watchStop.Cancel();
						});
					string resultMessage;

					try
					{
						resultMessage = deployment.Upload(bytes, full, restart);
					}
					catch (RestartRequiredException exception) when (!restart)
					{
						CliFeedback.Warning(exception.Message);
						stopwatch.Stop();

						if (Console.IsInputRedirected ||
						    Console.IsOutputRedirected ||
						    !AnsiConsole.Confirm("Restart the application and lose its current state?", false))
							return;

						stopwatch.Start();
						resultMessage = deployment.Upload(bytes, full, restart: true);
					}

					CliFeedback.Success($"{resultMessage} ({stopwatch.ElapsedMilliseconds} ms compile + upload)");

					if (function is not null)
					{
						var result =
							deployment.Invoke(Encoding.UTF8.GetBytes(string.Join('\0', [function, .. arguments])));
						if (result.Length > 0)
							Console.WriteLine(result);
					}
				});
				if (status != 0)
					CliFeedback.Warning("Compilation failed; the previous application is unchanged.");
			}
			catch (ProjectException exception)
			{
				CliFeedback.Error(exception.Message);
			}
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
				                                  or TimeoutException or InvalidOperationException or ArgumentException
				                                  or OverflowException)
			{
				CliFeedback.Error(exception.Message);
				deployment?.Dispose();
				deployment = null;
			}
		}
	}
}
