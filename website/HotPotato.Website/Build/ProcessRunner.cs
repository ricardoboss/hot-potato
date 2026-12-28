using System.Diagnostics;

namespace HotPotato.Website.Build;

internal static class ProcessRunner
{
	public static async Task Run(string path, string executable, params string[] arguments)
	{
		var start = new ProcessStartInfo(executable)
		{
			WorkingDirectory = path,
			UseShellExecute = false,
		};
		foreach (var argument in arguments)
			start.ArgumentList.Add(argument);

		using var process = Process.Start(start) ??
		                    throw new InvalidOperationException($"Could not start {executable}.");
		await process.WaitForExitAsync();

		if (process.ExitCode != 0)
			throw new InvalidOperationException($"{executable} exited with code {process.ExitCode}.");
	}
}
