using System.CommandLine;
using HotPotato.Projects;
using HotPotato.Cli.Toolchain;

namespace HotPotato.Cli.Commands;

internal static class NewCommand
{
	public static Command Create()
	{
		var name = new Argument<string>("name") { Description = "Name of the application project" };
		var target = TargetOption.Create();
		var command = new Command("new", "Create a runnable application project");
		command.Arguments.Add(name);
		command.Options.Add(target);
		command.SetAction(result => CreateApplication(result.GetValue(name)!, result.GetValue(target)));

		return command;
	}

	private static int CreateApplication(string name, string? target)
	{
		try
		{
			var directory = ProjectScaffolder.CreateApplication(
				Environment.CurrentDirectory,
				name,
				target,
				CliSelector.CurrentVersion);
			CliFeedback.Success($"Created application {directory}");

			return 0;
		}
		catch (Exception exception) when (exception is ProjectException or IOException or UnauthorizedAccessException
		                                  or ArgumentException or InvalidOperationException)
		{
			CliFeedback.Error(exception.Message);

			return 1;
		}
	}
}
