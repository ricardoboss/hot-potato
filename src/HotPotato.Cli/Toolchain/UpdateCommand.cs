using System.CommandLine;
using System.Text.Json;
using HotPotato.Projects;
using Semver;
using Tomlyn;

namespace HotPotato.Cli.Toolchain;

internal static class UpdateCommand
{
	public static bool ShouldCheck(string[] arguments, bool interactive, bool ci) =>
		interactive && !ci && arguments is [var command, ..] &&
		command is "new" or "compile" or "build" or "restore" or "package" or "run" or "device" or
			"upload" or "install" or "watch" or "invoke" or "format" &&
		arguments.All(argument => argument is not ("--help" or "-h" or "-?" or "/h" or "/?"));

	public static async Task<int> AfterCommand(ParseResult result, string[] arguments, int exitCode)
	{
		if (exitCode == 0 && result.Errors.Count == 0 &&
		    ShouldCheck(arguments, !Console.IsInputRedirected && !Console.IsOutputRedirected &&
			                          !Console.IsErrorRedirected, !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CI"))))
			_ = await Check(result, force: false);

		return exitCode;
	}

	public static async Task<int> Check(ParseResult result, bool force)
	{
		try
		{
			var settings = UpdateSettings.Read(UserDirectory(Environment.SpecialFolder.ApplicationData));
			if (!settings.Enabled && !force)
				return 0;

			var allowPrerelease = AllowPrerelease(result, settings, Environment.CurrentDirectory);
			var current = SemVersion.Parse(CliSelector.CurrentVersion, SemVersionStyles.Strict);
			if (CliSelector.VersionsDirectory(AppContext.BaseDirectory) is { } versions)
				foreach (var installed in InstalledCli.Discover(versions))
					if ((allowPrerelease || !installed.Version.IsPrerelease) &&
					    installed.Version.ComparePrecedenceTo(current) > 0)
						current = installed.Version;

			using var http = new HttpClient();
			http.DefaultRequestHeaders.UserAgent.ParseAdd("HotPotato/" + CliSelector.CurrentVersion);
			http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
			using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(4));
			var directory = Path.Combine(UserDirectory(Environment.SpecialFolder.LocalApplicationData), "cache");
			var checker = new UpdateChecker(directory, http, TimeProvider.System);
			var available = await checker.Check(current, allowPrerelease, force, timeout.Token);
			if (available is not null)
				CliFeedback.Warning($"Hot Potato {available} is available: {UpdateChecker.ReleaseUrl(available)}");
			else if (force)
				Console.WriteLine("No newer eligible CLI release found.");

			return 0;
		}
		catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException or IOException or
		                                  UnauthorizedAccessException or JsonException or TomlException or ProjectException or
		                                  ArgumentException or InvalidOperationException or KeyNotFoundException)
		{
			if (!force)
				return 0;

			CliFeedback.Error($"Could not check for CLI updates: {exception.Message}");
			return 1;
		}
	}

	private static string UserDirectory(Environment.SpecialFolder folder)
	{
		var directory = Environment.GetFolderPath(folder, Environment.SpecialFolderOption.DoNotVerify);
		if (string.IsNullOrEmpty(directory))
			throw new IOException("User configuration or cache directory is unavailable.");

		return Path.Combine(directory, "HotPotato");
	}

	internal static bool AllowPrerelease(ParseResult result, UpdateSettings settings, string directory)
	{
		try
		{
			var (project, _) = CliSelector.ProjectPath(result, directory);
			project ??= CliSelector.ProjectPath(result, directory, info: true).Project;
			if (project is null || ToolchainDocument.Read(Path.Combine(project, ProjectManifest.FileName)) is not { } toolchain)
				return settings.AllowPrerelease;

			return toolchain.AllowPrerelease ?? (toolchain.Cli is not null
				? CliVersionPolicy.FromSettings(toolchain, Path.Combine(project, ProjectManifest.FileName)).AllowPrerelease
				: settings.AllowPrerelease);
		}
		catch (Exception exception) when (exception is ProjectException or IOException or UnauthorizedAccessException or ArgumentException)
		{
			return settings.AllowPrerelease;
		}
	}
}
