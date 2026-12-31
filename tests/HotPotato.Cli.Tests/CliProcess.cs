using System.Diagnostics;
using System.Text;
using NUnit.Framework;

namespace HotPotato.Cli.Tests;

internal static class CliProcess
{
	internal static Task<CommandResult> Run(params string[] args) => RunInDirectory(Environment.CurrentDirectory, args);

	internal static Task<CommandResult> RunWithGitHubActions(params string[] args) =>
		RunInDirectory(Environment.CurrentDirectory, true, args);

	internal static Task<CommandResult> RunInDirectory(string directory, params string[] args) =>
		RunInDirectory(directory, false, args);

	private static async Task<CommandResult> RunInDirectory(string directory, bool githubActions, params string[] args)
	{
		var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "Cli", "hotpotato.dll");
		var startInfo = new ProcessStartInfo("dotnet")
		{
			WorkingDirectory = directory,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			StandardOutputEncoding = Encoding.UTF8,
			StandardErrorEncoding = Encoding.UTF8,
			UseShellExecute = false,
			CreateNoWindow = true,
		};
		if (githubActions)
		{
			startInfo.Environment["GITHUB_ACTIONS"] = "true";
			_ = startInfo.Environment.Remove("NO_COLOR");
		}

		startInfo.ArgumentList.Add(path);
		foreach (var argument in args)
			startInfo.ArgumentList.Add(argument);
		using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Could not start CLI");
		var output = process.StandardOutput.ReadToEndAsync();
		var error = process.StandardError.ReadToEndAsync();
		await process.WaitForExitAsync(TestContext.CurrentContext.CancellationToken);

		return new(process.ExitCode, await output, await error);
	}

	internal sealed record CommandResult(int ExitCode, string Output, string Error);
}
