using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using HotPotato.Cli.Toolchain;
using HotPotato.Projects;
using NUnit.Framework;
using Semver;

namespace HotPotato.Cli.Tests;

public sealed class CliSelectionTests
{
	[TestCase(null, null, null, "2.0.0")]
	[TestCase(null, null, true, "3.0.0-alpha.10")]
	[TestCase("1.0.1", null, null, "1.0.1")]
	[TestCase("1.0.2", null, null, null)]
	[TestCase("1.0.1", "patch", null, "1.0.1")]
	[TestCase("1.0.2", "patch", null, "1.0.3")]
	[TestCase("1.0.2", "latestPatch", null, "1.0.3")]
	[TestCase("1.0.4", "minor", null, "1.1.1")]
	[TestCase("1.0.4", "latestMinor", null, "1.2.0")]
	[TestCase("1.3.0", "major", null, "2.0.0")]
	[TestCase("1.0.1", "latestMajor", null, "2.0.0")]
	[TestCase("3.0.0-alpha.2", null, null, "3.0.0-alpha.2")]
	[TestCase("3.0.0-alpha.2", "latestMajor", null, "3.0.0-alpha.10")]
	[TestCase("3.0.0-alpha.2", "latestMajor", false, "3.0.0-alpha.2")]
	public void ResolvesCompatibleVersions(
		string? requested,
		string? rollForward,
		bool? allowPrerelease,
		string? expected)
	{
		var policy = CliVersionPolicy.FromSettings(new()
		{
			Cli = requested,
			RollForward = rollForward,
			AllowPrerelease = allowPrerelease,
		}, "hotpotato.toml");
		var installed = new[]
		{
			"3.0.0-alpha.2", "1.0.1", "1.0.3", "2.0.0", "1.1.1", "3.0.0-alpha.10", "1.2.0",
		}.Select(version => new InstalledCli(SemVersion.Parse(version, SemVersionStyles.Strict), "unused"));
		Assert.That(policy.Selectable(installed).FirstOrDefault()?.Version.ToString(), Is.EqualTo(expected));
	}

	[Test]
	public void RejectsInvalidSelectionPolicy()
	{
		Assert.Throws<ProjectException>(() => CliVersionPolicy.FromSettings(new() { Cli = "^1.0.0", }, "project"));
		Assert.Throws<ProjectException>(() =>
			CliVersionPolicy.FromSettings(new() { RollForward = "patch", }, "project"));
		Assert.Throws<ProjectException>(() =>
			CliVersionPolicy.FromSettings(new() { RollForward = "feature", }, "project"));
	}

	[Test]
	public async Task RoutesRealProjectCommandAndReportsPolicy()
	{
		if (!OperatingSystem.IsWindows())
			Assert.Ignore("Packaged toolchain currently uses the Windows launcher.");

		var fixture = Directory.CreateTempSubdirectory("hp-cli-selection-");
		try
		{
			var installed = fixture.CreateSubdirectory("versions");
			var launcher = CopyCli(installed, CliSelector.CurrentVersion);
			var compatible = CopyCli(installed, "1.2.3+12345678");
			var project = fixture.CreateSubdirectory("project with spaces");
			var manifest = Path.Combine(project.FullName, ProjectManifest.FileName);
			var newProject = await Run(launcher, fixture.FullName, "new", "app");
			Assert.That(newProject.ExitCode, Is.Zero, newProject.Error);
			var generated = File.ReadAllText(Path.Combine(fixture.FullName, "app", ProjectManifest.FileName));
			File.WriteAllText(manifest, generated.Split("[toolchain]", StringSplitOptions.None)[0]);
			File.Copy(Path.Combine(fixture.FullName, "app", "src", "Main.hp"),
				Path.Combine(project.CreateSubdirectory("src").FullName, "Main.hp"));

			var pin = "\n[toolchain]\ncli = \"1.2.3\"\n";
			File.AppendAllText(manifest, pin);
			var info = await Run(launcher, project.FullName, "--info");
			Assert.That(info.ExitCode, Is.Zero, info.Error);
			Assert.That(info.Output, Does.Contain("Resolved CLI: 1.2.3+12345678").And.Contain(manifest)
				.And.Contain("Available SDKs:").And.Contain("Selected SDK:").And.Contain("SDK policy source:"));
			var nested = await Run(launcher, Path.Combine(project.FullName, "src"), "--info");
			Assert.That(nested.ExitCode, Is.Zero, nested.Error);
			Assert.That(nested.Output, Does.Contain(manifest));
			var sdks = await Run(launcher, fixture.FullName, "--list-sdks");
			Assert.That(sdks.ExitCode, Is.Zero, sdks.Error);
			Assert.That(sdks.Output, Does.Contain("sdk"));
			var build = await Run(launcher, fixture.FullName, "build", project.Name, "--configuration", "Release");
			Assert.That(build.ExitCode, Is.Zero, build.Error);
			Assert.That(File.Exists(Path.Combine(project.FullName, "build", "release", "app.hpbc")), Is.True);

			// A selected executable that cannot initialize returns its own failure, rather than using the launcher.
			var selectedDll = Path.Combine(Path.GetDirectoryName(compatible)!, "hotpotato.dll");
			File.Move(selectedDll, selectedDll + ".disabled");
			var broken = await Run(launcher, project.FullName, "build");
			Assert.That(broken.ExitCode, Is.Not.Zero);

			// The packaged selector cannot silently fall back to an alpha for an unpinned project.
			File.WriteAllText(manifest, generated.Split("[toolchain]", StringSplitOptions.None)[0]);
			var alphaOnly = fixture.CreateSubdirectory("other").CreateSubdirectory("versions");
			var alphaLauncher = CopyCli(alphaOnly, "99.0.0-alpha.1");
			var failed = await Run(alphaLauncher, project.FullName, "build");
			Assert.That(failed.ExitCode, Is.Not.Zero);
			Assert.That(failed.Error, Does.Contain("No installed CLI satisfies"));
			var standalone = await Run(alphaLauncher, fixture.FullName, "--version");
			Assert.That(standalone.ExitCode, Is.Zero, standalone.Error);
		}
		finally
		{
			fixture.Delete(true);
		}
	}

	private static string CopyCli(DirectoryInfo versions, string version)
	{
		var release = versions.CreateSubdirectory(version);
		var bin = release.CreateSubdirectory("bin");
		var source = new DirectoryInfo(Path.Combine(TestContext.CurrentContext.TestDirectory, "Cli"));
		foreach (var file in source.GetFiles())
			file.CopyTo(Path.Combine(bin.FullName, file.Name));

		var sdkSource = Path.Combine(TestContext.CurrentContext.TestDirectory, "Sdk");
		var files = new List<object>();

		foreach (var path in Directory.GetFiles(sdkSource, "*", SearchOption.AllDirectories))
		{
			var relative = "sdk/" + Path.GetRelativePath(sdkSource, path).Replace('\\', '/');
			var destination = Path.Combine(release.FullName, relative);
			_ = Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
			File.Copy(path, destination);
			files.Add(new
			{
				path = relative,
				sha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))),
			});
		}

		File.WriteAllText(Path.Combine(release.FullName, "release.json"), JsonSerializer.Serialize(new { files, }));

		return Path.Combine(bin.FullName, "hotpotato.exe");
	}

	private static async Task<CliProcess.CommandResult> Run(string executable, string directory, params string[] args)
	{
		var start = new ProcessStartInfo(executable)
		{
			WorkingDirectory = directory,
			UseShellExecute = false,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
		};
		foreach (var argument in args)
			start.ArgumentList.Add(argument);

		using var process = Process.Start(start)!;
		var output = process.StandardOutput.ReadToEndAsync();
		var error = process.StandardError.ReadToEndAsync();
		await process.WaitForExitAsync(TestContext.CurrentContext.CancellationToken);

		return new(process.ExitCode, await output, await error);
	}
}
