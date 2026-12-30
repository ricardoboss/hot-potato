using System.CommandLine;
using HotPotato.Projects;

namespace HotPotato.Cli.Commands;

internal static class PackageCommand
{
	public static Command Create()
	{
		var command = new Command("package", "Manage project dependencies");
		command.Subcommands.Add(Add());
		command.Subcommands.Add(Remove());

		return command;
	}

	private static Command Add()
	{
		var name = new Argument<string>("name") { Description = "Library package name", };
		var project = ProjectOption();
		var path = new Option<string?>("--path") { Description = "Local library directory relative to the project", };
		path.CompletionSources.Add(CompletionSources.ProjectPaths);
		var git = new Option<string?>("--git") { Description = "Git repository URL or local repository path", };
		var branch = new Option<string?>("--branch") { Description = "Git branch", };
		var tag = new Option<string?>("--tag") { Description = "Git tag", };
		var rev = new Option<string?>("--rev") { Description = "Git commit", };
		var subdir = new Option<string?>("--subdir") { Description = "Library directory inside the Git repository", };
		var command = new Command("add", "Add and restore a library package");
		command.Arguments.Add(name);
		foreach (var option in new Option[] { project, path, git, branch, tag, rev, subdir, })
			command.Options.Add(option);

		command.SetAction(result => Execute(() =>
		{
			var package = result.GetValue(name)!;
			new PackageEditor().Add(result.GetValue(project)!, package, new()
			{
				Path = result.GetValue(path),
				Git = result.GetValue(git),
				Branch = result.GetValue(branch),
				Tag = result.GetValue(tag),
				Rev = result.GetValue(rev),
				Subdir = result.GetValue(subdir),
			});
			CliFeedback.Success($"Added {package}.");
		}));

		return command;
	}

	private static Command Remove()
	{
		var name = new Argument<string>("name") { Description = "Library package name", };
		var project = ProjectOption();
		var command = new Command("remove", "Remove a library package and restore remaining dependencies");
		command.Arguments.Add(name);
		command.Options.Add(project);
		command.SetAction(result => Execute(() =>
		{
			var package = result.GetValue(name)!;
			new PackageEditor().Remove(result.GetValue(project)!, package);
			CliFeedback.Success($"Removed {package}.");
		}));

		return command;
	}

	private static Option<string> ProjectOption()
	{
		var project = new Option<string>("--project")
		{
			Description = "Project directory or manifest",
			DefaultValueFactory = _ => ".",
		};
		project.CompletionSources.Add(CompletionSources.ProjectPaths);

		return project;
	}

	private static int Execute(Action action)
	{
		try
		{
			action();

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
