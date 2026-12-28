using System.Diagnostics;
using HotPotato.Website.Content;

namespace HotPotato.Website.Build;

internal static class SampleChecker
{
	public static async Task Check(string repository, IEnumerable<Article> articles)
	{
		var runtime = Path.Combine(repository, "runtime");
		await ProcessRunner.Run(runtime, "cargo", "build", "--release", "--locked");
		var vm = Path.Combine(runtime,
			"target",
			"release",
			OperatingSystem.IsWindows() ? "hotpotato-vm.exe" : "hotpotato-vm");
		var file = Path.GetTempFileName();

		try
		{
			foreach (var article in articles)
			foreach (var sample in article.Samples)
			{
				await File.WriteAllBytesAsync(file, sample.Image);
				var start = new ProcessStartInfo(vm)
				{
					RedirectStandardOutput = true,
					RedirectStandardError = true,
					UseShellExecute = false,
				};
				start.ArgumentList.Add(file);
				start.ArgumentList.Add(sample.Function);
				foreach (var argument in sample.Arguments.Split(' ',
					         StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
					start.ArgumentList.Add(argument);

				using var process = Process.Start(start) ??
				                    throw new InvalidOperationException("Could not start host VM.");
				var output = process.StandardOutput.ReadToEndAsync();
				var error = process.StandardError.ReadToEndAsync();
				await process.WaitForExitAsync();
				var value = (await output).Trim();

				if (process.ExitCode != 0 || !string.Equals(value, sample.Expected, StringComparison.Ordinal))
					throw new InvalidOperationException(
						$"{article.Slug}: {sample.Function} expected {sample.Expected}, got {value} {await error}.");

				Console.WriteLine($"{article.Slug}: {sample.Function} = {value}");
			}
		}
		finally
		{
			File.Delete(file);
		}
	}
}
