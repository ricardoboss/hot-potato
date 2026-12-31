using System.CommandLine;
using HotPotato.Projects;

namespace HotPotato.Cli.Commands;

internal static class RestoreCommand
{
	public static Command Create()
	{
		var project = new Argument<string>("project")
		{
			Description = "Project directory or manifest",
			Arity = ArgumentArity.ZeroOrOne,
			DefaultValueFactory = _ => ".",
		};
		project.CompletionSources.Add(CompletionSources.ProjectPaths);
		var update = new Option<bool>("--update")
		{
			Description = "Resolve compatible SDK and Git dependencies again and update the lockfile",
		};
		var command = new Command("restore", "Restore project dependencies");
		command.Arguments.Add(project);
		command.Options.Add(update);
		command.SetAction(result => Restore(result.GetValue(project)!, result.GetValue(update)));

		return command;
	}

	private static int Restore(string path, bool update)
	{
		try
		{
			var graph = new ProjectResolver().Restore(path, update);
			CliFeedback.Success($"Restored {graph.Projects.Count - 1} dependencies.");

			return 0;
		}
		catch (Exception exception) when (exception is ProjectException or IOException or UnauthorizedAccessException
			                                  or ArgumentException)
		{
			CliFeedback.Error(exception.Message);

			return 1;
		}
	}
}
