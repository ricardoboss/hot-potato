using System.Diagnostics;

namespace HotPotato.Cli;

internal static class BundledTool
{
	public static string Find(string executable, string developmentPath)
	{
		var name = OperatingSystem.IsWindows() ? executable + ".exe" : executable;
		var installed = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "libexec", name));

		if (File.Exists(installed))
			return installed;

		for (var directory = new DirectoryInfo(AppContext.BaseDirectory);
		     directory is not null;
		     directory = directory.Parent)
		{
			var candidate = Path.Combine(directory.FullName, developmentPath, name);

			if (File.Exists(candidate))
				return candidate;
		}

		throw new IOException(
			$"Could not find {name}. Install the Hot Potato toolchain or build the corresponding runtime tool.");
	}

	public static Process Start(string executable, IEnumerable<string> arguments, bool captureOutput = false)
	{
		var info = new ProcessStartInfo(executable)
		{
			UseShellExecute = false,
			RedirectStandardOutput = captureOutput,
		};
		foreach (var argument in arguments)
			info.ArgumentList.Add(argument);

		return Process.Start(info) ?? throw new IOException($"Could not start {executable}.");
	}
}
