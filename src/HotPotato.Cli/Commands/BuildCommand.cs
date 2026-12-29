using System.CommandLine;
using System.Text.Json;
using HotPotato.Bytecode;
using HotPotato.Projects;

namespace HotPotato.Cli.Commands;

internal static class BuildCommand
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
		var configuration = new Option<string>("--configuration")
		{
			Description = "Build configuration (Debug or Release)",
			DefaultValueFactory = _ => "Debug",
		};
		configuration.AcceptOnlyFromAmong("Debug", "Release");
		var target = TargetOption.Create();
		var command = new Command("build", "Build an application or library project");
		command.Arguments.Add(project);
		command.Options.Add(configuration);
		command.Options.Add(target);
		command.SetAction(result =>
			Build(result.GetValue(project)!, result.GetValue(configuration)!, result.GetValue(target)));

		return command;
	}

	private static int Build(string path, string configuration, string? target)
	{
		try
		{
			var graph = new ProjectResolver().Restore(path);

			return InspectionCommand.RunProject(graph,
				program =>
				{
					if (!graph.Root.IsApplication)
					{
						CliFeedback.Success($"Built library {graph.Root.Name}.");

						return;
					}

					var directory = Path.Combine(graph.Root.Directory, "build", configuration.ToLowerInvariant());
					Directory.CreateDirectory(directory);
					var destination = Path.Combine(directory, graph.Root.Name + ".hpbc");
					var image = BytecodeEmitter.EmitApplication(program, debug: configuration == "Debug");
					File.WriteAllBytes(destination, image.Bytes);

					using var stream = File.Create(Path.ChangeExtension(destination, ".map.json"));
					using var writer = new Utf8JsonWriter(stream,
						new()
						{
							Indented = true,
						});
					writer.WriteStartArray();

					foreach (var location in image.SourceMap)
					{
						writer.WriteStartObject();
						writer.WriteNumber("function", location.FunctionIndex);
						writer.WriteNumber("offset", location.Offset);
						if (location.Span.Path is { } source)
							writer.WriteString("file",
								Path.GetRelativePath(graph.Root.Directory, source).Replace('\\', '/'));
						writer.WriteNumber("line", location.Span.Line);
						writer.WriteNumber("column", location.Span.Column);
						writer.WriteNumber("length", location.Span.Length);
						writer.WriteEndObject();
					}

					writer.WriteEndArray();
					writer.Flush();
					CliFeedback.Success($"{destination} ({image.Bytes.Length} bytes)");
				},
				target);
		}
		catch (Exception exception) when (exception is ProjectException or IOException or UnauthorizedAccessException
			                                  or OverflowException or ArgumentException or InvalidOperationException)
		{
			CliFeedback.Error(exception.Message);

			return 1;
		}
	}
}
