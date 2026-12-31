using Semver;

namespace HotPotato.Cli.Toolchain;

internal sealed record InstalledCli(SemVersion Version, string Executable)
{
	public string Directory => Path.GetDirectoryName(Path.GetDirectoryName(Executable))!;

	public static InstalledCli[] Discover(string versions)
	{
		var executable = OperatingSystem.IsWindows() ? "hotpotato.exe" : "hotpotato";
		var installed = new List<InstalledCli>();
		foreach (var directory in System.IO.Directory.EnumerateDirectories(versions))
		{
			var path = Path.Combine(directory, "bin", executable);
			if (SemVersion.TryParse(Path.GetFileName(directory), SemVersionStyles.Strict, out var version) &&
			    File.Exists(Path.Combine(directory, "release.json")) && File.Exists(path))
				installed.Add(new(version, path));
		}

		return [.. installed];
	}
}
