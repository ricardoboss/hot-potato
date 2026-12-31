using System.CommandLine;
using System.Diagnostics;
using System.Reflection;
using HotPotato.Projects;
using Semver;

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
		if (arguments is ["--list-sdks"])
			return false;
		var info = arguments is ["--info"];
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

			var project = ProjectPath(result, currentDirectory, info || arguments is ["--version"]);
			var manifest = project is not null ? Path.Combine(project, ProjectManifest.FileName) : null;
			var installed = versions is not null ? InstalledCli.Discover(versions) : [];
			var settings = manifest is not null ? ToolchainDocument.Read(manifest) : null;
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
				}

				throw new ProjectException(
					$"{manifest}: No installed CLI satisfies {policy}. " +
					$"Installed CLI versions: {string.Join(", ", installed.Select(candidate => candidate.Version))}. " +
					"Install a compatible release or adjust [toolchain].");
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

	internal static string? ProjectPath(ParseResult result, string directory, bool info = false)
	{
		var command = result.CommandResult.Command.Name;
		if (info || command is "lsp")
			return ManifestDirectory(directory);

		if (command is "add" or "remove")
			return ManifestDirectory(result.GetValue<string>("--project") ?? directory);

		if (command is "build" or "restore")
			return ManifestDirectory(result.GetValue<string>("project") ?? directory);

		if (command == "watch" && result.GetValue<bool>("--device-only"))
			return null;

		if (command is "run" or "upload" or "watch" or "install")
		{
			var input = result.GetValue<string>("project-or-file") ?? directory;
			var project = ManifestDirectory(input);
			if (project is null && command == "run" &&
			    !Path.GetExtension(input).Equals(".hp", StringComparison.OrdinalIgnoreCase) &&
			    !Path.GetExtension(input).Equals(".hpbc", StringComparison.OrdinalIgnoreCase) &&
			    !Directory.Exists(input))
				return ManifestDirectory(directory);

			return project;
		}

		if (command == "format")
		{
			var inputs = result.GetValue<string[]>("project-or-files") ?? [];
			if (inputs.Length == 0)
				return ManifestDirectory(directory);

			string?[] projects =
			[
				.. inputs.Select(ManifestDirectory).Where(project => project is not null)
					.Distinct(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal),
			];
			if (projects.Length > 1)
				throw new ProjectException("Format one project at a time when selecting its CLI version.");

			return projects.FirstOrDefault();
		}

		return null;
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
