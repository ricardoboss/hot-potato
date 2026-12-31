using System.CommandLine;
using System.Diagnostics;
using System.Reflection;
using HotPotato.Projects;
using Semver;
using Spectre.Console;

namespace HotPotato.Cli.Toolchain;

internal static class CliSelector
{
	private const string DispatchMarker = "HOTPOTATO_SELECTED_CLI";
	private static readonly StringComparison pathComparison =
		OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

	public static string CurrentVersion =>
		typeof(CliSelector).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;

	public static bool TryDispatch(ParseResult result, string[] arguments, out int exitCode)
	{
		exitCode = 0;
		var info = arguments is ["--info"];
		if (arguments is ["--version"] or ["--list-sdks"] or ["__complete", _] or ["help", ..] ||
		    !info && result.Errors.Count != 0 || arguments.Any(argument => argument is "--help" or "-h" or "-?"))
			return false;
		var currentDirectory = Environment.CurrentDirectory;
		var marker = Environment.GetEnvironmentVariable(DispatchMarker);
		Environment.SetEnvironmentVariable(DispatchMarker, null);
		if (marker is not null && string.Equals(marker, Environment.ProcessPath, pathComparison))
			return false;

		try
		{
			var versions = VersionsDirectory(AppContext.BaseDirectory);
			if (versions is null && !info)
				return false;

			var (project, required) = ProjectPath(result, currentDirectory, info);
			var manifest = project is not null ? Path.Combine(project, ProjectManifest.FileName) : null;
			var installed = versions is not null ? InstalledCli.Discover(versions) : [];
			var settings = manifest is not null ? ToolchainDocument.Read(manifest) : null;
			if (!info && !required && settings?.Cli is null)
				return false;

			var policy = manifest is not null ? CliVersionPolicy.FromSettings(settings ?? new(), manifest) : null;
			var policySource = settings is not null ? manifest : null;

			if (versions is null || policy is null)
			{
				if (info)
				{
					WriteInfo(CurrentVersion, installed, policy, policySource, versions is null);
					SdkInfo.Write(project);
				}

				return false;
			}

			var selected = policy.Selectable(installed).FirstOrDefault();
			if (info)
				WriteInfo(selected?.Version.ToString(), installed, policy, policySource, false);

			if (selected is null)
			{
				if (info)
				{
					SdkInfo.WriteInventory();
					Console.WriteLine("Selected SDK: (no compatible CLI)");

					return false;
				}

				if (!required)
					return false;

				var latest = policy.Requested is null
					? (policy with { AllowPrerelease = true, }).Selectable(installed).FirstOrDefault()
					: null;
				if (latest is not null)
				{
					var version = latest.Version.ToString();
					var suggestion = $"Pin [toolchain].cli = \"{version}\" in {manifest}.";
					if (settings?.RollForward is not null)
						suggestion += " Set roll-forward = \"disable\" for an exact pin.";

					if (Console.IsInputRedirected || Console.IsOutputRedirected ||
					    !AnsiConsole.Confirm(Markup.Escape($"No compatible CLI. {suggestion} Apply this change?"), false))
						throw new ProjectException($"No installed CLI satisfies {policy}. {suggestion}");

					ToolchainDocument.PinCli(manifest!, version);
					selected = latest;
				}
				else
					throw new ProjectException($"{manifest}: No installed CLI satisfies {policy}. " +
					                           "Install a compatible release or adjust [toolchain]. Use --info to inspect installed versions.");
			}

			if (info)
			{
				SdkInfo.Write(project, selected.Version.ToString(), selected.Directory);

				return false;
			}

			var running = SemVersion.Parse(CurrentVersion, SemVersionStyles.Strict);
			if (selected.Version.Equals(running) ||
			    string.Equals(selected.Executable, Environment.ProcessPath, pathComparison))
				return false;

			var start = new ProcessStartInfo(selected.Executable)
			{
				WorkingDirectory = currentDirectory,
				UseShellExecute = false,
			};
			start.Environment[DispatchMarker] = selected.Executable;
			foreach (var argument in arguments)
				start.ArgumentList.Add(argument);

			using var process = Process.Start(start) ??
			                    throw new InvalidOperationException("Could not start selected CLI.");
			ConsoleCancelEventHandler handler = (_, eventArgs) => eventArgs.Cancel = true;
			Console.CancelKeyPress += handler;
			try
			{
				process.WaitForExit();
				exitCode = process.ExitCode;
			}
			finally
			{
				Console.CancelKeyPress -= handler;
			}

			return true;
		}
		catch (Exception exception) when (exception is ProjectException or IOException or UnauthorizedAccessException
		                                  or ArgumentException or InvalidOperationException
		                                  or System.ComponentModel.Win32Exception)
		{
			CliFeedback.Error(exception.Message);
			exitCode = 1;

			return true;
		}
	}

	private static void WriteInfo(string? selected, InstalledCli[] installed, CliVersionPolicy? policy,
		string? manifest, bool development)
	{
		Console.WriteLine($"Launcher CLI: {CurrentVersion}");
		Console.WriteLine($"Resolved CLI: {selected ?? "(no compatible installation)"}");
		var versions = string.Join(", ", installed.Select(candidate => candidate.Version));
		Console.WriteLine($"Available CLI versions: {versions}");
		Console.WriteLine($"CLI policy: {policy?.ToString() ?? "(standalone command)"}");
		Console.WriteLine($"CLI policy source: {manifest ?? "(default)"}");
		if (development)
			Console.WriteLine("CLI layout: development executable (no installed toolchain selection)");
	}

	internal static string? VersionsDirectory(string baseDirectory)
	{
		var bin = new DirectoryInfo(baseDirectory);
		var release = bin.Parent;
		if (release?.Parent is not { } parent || bin.Name != "bin" ||
		    !File.Exists(Path.Combine(release.FullName, "release.json")))
			return null;

		var versions = parent.Name == "versions" ? parent.FullName :
			release.Name == "current" ? Path.Combine(parent.FullName, "versions") : null;

		return versions is not null && Directory.Exists(versions) ? versions : null;
	}

	internal static (string? Project, bool Required) ProjectPath(ParseResult result, string directory, bool info = false)
	{
		var command = result.CommandResult.Command.Name;
		if (info || command is "lsp")
			return (ManifestDirectory(directory), false);

		if (command is "add" or "remove")
			return (ExplicitProject(result.GetValue<string>("--project") ?? directory), true);

		if (command is "build" or "restore")
			return (ExplicitProject(result.GetValue<string>("project") ?? directory), true);

		if (command is "compile" or "tokens" or "parse" or "ast" or "ir" or "highlight")
			return (ManifestDirectory(result.GetValue<string>("file") ?? directory), false);

		if (command == "watch" && result.GetValue<bool>("--device-only"))
			return (null, false);

		if (command is "run" or "upload" or "watch" or "install")
		{
			var input = result.GetValue<string>("project-or-file") ?? directory;
			if (ExplicitProject(input) is { } project)
				return (project, true);

			if (command == "run" &&
			    !Path.GetExtension(input).Equals(".hp", StringComparison.OrdinalIgnoreCase) &&
			    !Path.GetExtension(input).Equals(".hpbc", StringComparison.OrdinalIgnoreCase) &&
			    !Directory.Exists(input))
				return (ExplicitProject(directory), true);

			return (ManifestDirectory(input), false);
		}

		if (command == "format")
		{
			var inputs = result.GetValue<string[]>("project-or-files") ?? [];
			if (inputs.Length == 0)
				return (ExplicitProject(directory), true);

			var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
			string?[] projects = [.. inputs.Select(ExplicitProject).OfType<string>().Distinct(comparer)];
			if (projects.Length > 1)
				throw new ProjectException("Format one project at a time when selecting its CLI version.");

			if (projects is [var project])
				return (project, true);

			string?[] nearest = [.. inputs.Select(ManifestDirectory).OfType<string>().Distinct(comparer)];

			return (nearest is [var sourceProject] ? sourceProject : null, false);
		}

		return (null, false);
	}

	private static string? ExplicitProject(string input)
	{
		if (!ProjectManifest.IsProjectInput(input))
			return null;
		var path = Path.GetFullPath(input);
		var directory = Directory.Exists(path) ? path : Path.GetDirectoryName(path);

		return directory is not null && File.Exists(Path.Combine(directory, ProjectManifest.FileName)) ? directory : null;
	}

	private static string? ManifestDirectory(string input)
	{
		var path = Path.GetFullPath(input);
		var directory = Directory.Exists(path) ? path : Path.GetDirectoryName(path);
		while (directory is not null)
		{
			if (File.Exists(Path.Combine(directory, ProjectManifest.FileName)))
				return directory;

			directory = Path.GetDirectoryName(directory);
		}

		return null;
	}
}
