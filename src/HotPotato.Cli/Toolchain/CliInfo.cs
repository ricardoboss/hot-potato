using System.Runtime.InteropServices;
using HotPotato.Projects;
using Semver;
using Spectre.Console;

namespace HotPotato.Cli.Toolchain;

internal static class CliInfo
{
	public static void List()
	{
		if (CliSelector.VersionsDirectory(AppContext.BaseDirectory) is not { } versions)
			return;

		foreach (var cli in InstalledCli.Discover(versions)
			         .OrderByDescending(candidate => candidate.Version, SemVersion.PrecedenceComparer)
			         .ThenBy(candidate => candidate.Version.ToString(), StringComparer.Ordinal))
			Console.WriteLine($"{cli.Version}  {cli.Directory}");
	}

	public static void Write(
		string? selected,
		string? project,
		CliVersionPolicy? policy,
		bool development,
		string? selectedDirectory = null)
	{
		SdkInfo? sdk = null;
		try
		{
			if (selected is not null)
				sdk = SdkInfo.Resolve(project, selectedDirectory is null ? null : selected, selectedDirectory);
		}
		finally
		{
			WriteTable(selected, sdk, policy, development);
			if (selected != CliSelector.CurrentVersion)
				Detail("Launcher", CliSelector.CurrentVersion);

			if (project is not null)
				Detail("Manifest", Path.Combine(project, ProjectManifest.FileName));

			if (sdk?.LockFile is { } lockFile)
				Detail("Lock", project is not null ? Path.GetRelativePath(project, lockFile) : lockFile);
		}
	}

	private static void WriteTable(string? selected, SdkInfo? sdk, CliVersionPolicy? policy, bool development)
	{
		var cliVersion = selected ?? "Unavailable";
		var sdkVersion = sdk?.Version ?? "Unavailable";
		var cliRequested = policy?.Requested?.ToString() ?? "—";
		var sdkRequested = sdk?.Range ?? "—";
		var cliPolicy = development ? "Development" : policy is null ? "Current" : Policy(policy);
		var sdkPolicy = sdk?.Selection ?? "—";
		var selectedWidth = Math.Max("Selected".Length, Math.Max(cliVersion.Length, sdkVersion.Length)) + 3;
		var requestedWidth = Math.Max("Requested".Length, Math.Max(cliRequested.Length, sdkRequested.Length)) + 3;
		var title = $"Hot Potato · {RuntimeInformation.RuntimeIdentifier}";
		if (Console.IsOutputRedirected)
			Console.WriteLine(title);
		else
			AnsiConsole.MarkupLine($"[bold aqua]Hot Potato[/] [grey]· {Markup.Escape(RuntimeInformation.RuntimeIdentifier)}[/]");

		Console.WriteLine();
		Row("", "Selected", "Requested", "Policy", "grey");
		Row("CLI", cliVersion, cliRequested, cliPolicy, selected is null ? "yellow" : "bold");
		Row("SDK", sdkVersion, sdkRequested, sdkPolicy, sdk is null ? "yellow" : "bold");
		Console.WriteLine();

		return;

		void Row(string label, string version, string requested, string mode, string style)
		{
			var labelColumn = label.PadRight(7);
			var selectedColumn = version.PadRight(selectedWidth);
			var requestedColumn = requested.PadRight(requestedWidth);
			if (Console.IsOutputRedirected)
				Console.WriteLine($"{labelColumn}{selectedColumn}{requestedColumn}{mode}");
			else
				AnsiConsole.MarkupLine($"[grey]{Markup.Escape(labelColumn)}[/][{style}]{Markup.Escape(selectedColumn)}[/]" +
				                       $"[grey]{Markup.Escape(requestedColumn + mode)}[/]");
		}
	}

	private static string Policy(CliVersionPolicy policy)
	{
		var mode = policy.RollForward switch
		{
			RollForward.Disable => "Exact",
			RollForward.LatestPatch => "Latest patch",
			RollForward.LatestMinor => "Latest minor",
			RollForward.LatestMajor => "Latest major",
			_ => policy.RollForward.ToString(),
		};

		return $"{mode} · Pre {(policy.AllowPrerelease ? "✓" : "✗")}";
	}

	private static void Detail(string label, string value)
	{
		var column = label.PadRight(10);
		if (Console.IsOutputRedirected)
			Console.WriteLine($"{column}{value}");
		else
			AnsiConsole.MarkupLine($"[grey]{Markup.Escape(column)}[/]{Markup.Escape(value)}");
	}
}
