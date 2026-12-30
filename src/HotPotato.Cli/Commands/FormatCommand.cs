using System.CommandLine;
using HotPotato.Projects;
using HotPotato.Tooling.Formatting;

namespace HotPotato.Cli.Commands;

internal static class FormatCommand
{
	public static Command Create()
	{
		var inputs = new Argument<string[]>("project-or-files")
		{
			HelpName = "project-or-files",
			Description = "Project directory, manifest or source files (defaults to current project)",
			Arity = ArgumentArity.ZeroOrMore,
		};
		inputs.CompletionSources.Add(CompletionSources.WatchPaths);
		var write = new Option<bool>("--write")
		{
			Description = "Write formatted source back to the files",
		};
		var check = new Option<bool>("--check")
		{
			Description = "Fail unless source is already formatted",
		};
		var command = new Command("format", "Normalize source whitespace and indentation");
		command.Arguments.Add(inputs);
		command.Options.Add(write);
		command.Options.Add(check);
		command.SetAction(result =>
		{
			var paths = result.GetValue(inputs) ?? [];
			var shouldWrite = result.GetValue(write);
			var shouldCheck = result.GetValue(check);

			if (shouldWrite && shouldCheck)
			{
				CliFeedback.Error("--write and --check are mutually exclusive.");

				return 1;
			}

			return Format(paths.Length == 0 ? ["."] : paths, shouldWrite, shouldCheck);
		});

		return command;
	}

	private static int Format(string[] inputs, bool shouldWrite, bool shouldCheck)
	{
		try
		{
			var paths = inputs.SelectMany(input => ProjectManifest.IsProjectInput(input)
					? ProjectManifest.Load(input).ReadSources(new HashSet<string>()).Select(source => source.Source.Path!)
					: [Path.GetFullPath(input)])
				.Distinct(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal)
				.ToArray();
			var code = 0;
			foreach (var path in paths)
			{
				if (!shouldWrite && !shouldCheck && paths.Length > 1)
					Console.WriteLine($"--- {path} ---");

				if (FormatFile(path, shouldWrite, shouldCheck) != 0)
					code = 1;

				if (!shouldWrite && !shouldCheck && paths.Length > 1)
					Console.WriteLine();
			}

			return code;
		}
		catch (Exception exception) when (exception is ProjectException or IOException or UnauthorizedAccessException
		                                  or ArgumentException)
		{
			CliFeedback.Error(exception.Message);

			return 1;
		}
	}

	private static int FormatFile(string path, bool shouldWrite, bool shouldCheck)
	{
		var exitCode = 0;
		var parseExit = InspectionCommand.Run(path,
			source =>
			{
				if (!source.Succeeded)
					return;

				if (SourceFormatter.Format(source) is not { } formatted)
				{
					CliFeedback.Error("Formatting would change source tokens; no changes made.");
					exitCode = 1;

					return;
				}

				if (shouldCheck)
				{
					if (formatted != source.Source.Text)
					{
						CliFeedback.Error($"Needs formatting: {path}");
						exitCode = 1;
					}

					return;
				}

				if (shouldWrite)
				{
					if (formatted != source.Source.Text)
						File.WriteAllText(path, formatted);

					return;
				}

				Console.Write(formatted);
			});

		return parseExit != 0 ? parseExit : exitCode;
	}
}
