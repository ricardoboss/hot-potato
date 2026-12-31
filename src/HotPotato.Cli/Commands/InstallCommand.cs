using System.CommandLine;
using System.Text.Json;
using HotPotato.Bytecode;
using HotPotato.Cli.Deployment;
using HotPotato.Projects;

namespace HotPotato.Cli.Commands;

internal static class InstallCommand
{
	public static Command Create()
	{
		var file = new Argument<string>("project-or-file")
		{
			Arity = ArgumentArity.ZeroOrOne,
			Description = "Source, bytecode file or project",
			DefaultValueFactory = _ => ".",
		};
		file.CompletionSources.Add(CompletionSources.ProgramPaths);
		var port = DeviceDiscovery.PortOption();
		var configuration = new Option<string>("--configuration")
		{
			Description = "Build configuration (Debug or Release)",
			DefaultValueFactory = _ => "Release",
		};
		configuration.AcceptOnlyFromAmong("Debug", "Release");
		var trace = new Option<bool>("--trace-protocol")
		{
			Description = "Print decoded protocol requests and responses",
		};
		var target = TargetOption.Create();
		var command = new Command("install", "Install an application in flash and start it automatically at boot");
		command.Arguments.Add(file);
		command.Options.Add(port);
		command.Options.Add(configuration);
		command.Options.Add(trace);
		command.Options.Add(target);
		command.SetAction(result => Install(result.GetValue(file)!, result.GetValue(port),
			result.GetValue(configuration)!, result.GetValue(trace), result.GetValue(target)));

		return command;
	}

	private static int Install(string file, string? port, string configuration, bool trace, string? target)
	{
		try
		{
			if (Path.GetExtension(file).Equals(".hpbc", StringComparison.OrdinalIgnoreCase))
			{
				Send(File.ReadAllBytes(file), port, trace);

				return 0;
			}

			return InspectionCommand.RunProgram(file,
				program => Send(BytecodeEmitter.EmitApplication(program, debug: configuration == "Debug").Bytes,
					port, trace), target);
		}
		catch (Exception exception) when (exception is ProjectException or IOException or UnauthorizedAccessException
		                                  or TimeoutException or InvalidOperationException or ArgumentException or JsonException)
		{
			CliFeedback.Error(exception.Message);

			return 1;
		}
	}

	private static void Send(byte[] image, string? port, bool trace)
	{
		using var deployment = new DeviceSession(DeviceDiscovery.SelectPort(port), trace);
		CliFeedback.Success(deployment.Install(image));
	}
}
