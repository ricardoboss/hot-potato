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
	[TestCase(null, "1.0.0+11111111", "1.0.0+11111111")]
	[TestCase("1.0.0+ffffffff", "1.0.0+11111111", "1.0.0+ffffffff")]
	[TestCase(null, "0.9.0+11111111", "1.0.0+ffffffff")]
	public void PrefersRunningBuildWhenPrecedenceIsEqual(string? requested, string running, string expected)
	{
		string[] versions = ["1.0.0+ffffffff", "1.0.0+11111111", "0.9.0+11111111"];
		var installed = versions.Select(version =>
			new InstalledCli(SemVersion.Parse(version, SemVersionStyles.Strict), "unused"));
		var policy = CliVersionPolicy.FromSettings(new() { Cli = requested, }, "project");
		var selected = policy.Select(installed, SemVersion.Parse(running, SemVersionStyles.Strict));
		Assert.That(selected?.Version.ToString(), Is.EqualTo(expected));
	}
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
		Assert.That(policy.Select(installed)?.Version.ToString(), Is.EqualTo(expected));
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
			var generated = File.ReadAllText(Path.Combine(fixture.FullName, "app", ProjectManifest.FileName))
				.Replace("[project]\n", "[project]\nname = \"app\"\nnamespace = \"App\"\n");
			await File.WriteAllTextAsync(manifest, generated.Split("[toolchain]")[0]);
			File.Copy(Path.Combine(fixture.FullName, "app", "src", "Main.hp"),
				Path.Combine(project.CreateSubdirectory("src").FullName, "Main.hp"));

			const string pin = "\n[toolchain]\ncli = \"1.2.3\"\n";
			await File.AppendAllTextAsync(manifest, pin);
			var info = await Run(launcher, project.FullName, "--info");
			Assert.That(info.ExitCode, Is.Zero, info.Error);
			Assert.That(info.Output, Does.Contain("Selected").And.Contain("Requested").And.Contain("Policy").And.Contain(manifest));
			Assert.That(info.Output, Does.Match(@"CLI +1\.2\.3\+12345678").And.Contain(CliSelector.CurrentVersion));
			Assert.That(info.Output, Does.Contain("Launcher").And.Contain("Latest compatible").And.Contain("Exact \u00b7 Pre \u2717"));
			Assert.That(info.Output, Does.Not.Contain("Available CLI versions"));
			Assert.That(info.Output, Does.Not.Contain("Available SDKs"));
			Assert.That(info.Output, Does.Contain("Manifest").And.Contain(ProjectManifest.Load(project.FullName).Sdk)
				.And.Not.Contain("SDK requested").And.Not.Contain("SDK source"));
			Assert.That(info.Output.Contains('\u001b'), Is.False);
			var standaloneInfo = await Run(launcher, fixture.FullName, "--info");
			Assert.That(standaloneInfo.ExitCode, Is.Zero, standaloneInfo.Error);
			Assert.That(standaloneInfo.Output, Does.Contain("Current").And.Contain("Bundled")
				.And.Not.Contain("Launcher").And.Not.Contain("1.2.3+12345678"));
			Assert.That(standaloneInfo.Output.Contains('\u001b'), Is.False);
			var clis = await Run(launcher, project.FullName, "--list-clis");
			Assert.That(clis.ExitCode, Is.Zero, clis.Error);
			Assert.That(clis.Output, Does.Contain(CliSelector.CurrentVersion).And.Contain("1.2.3+12345678")
				.And.Contain(installed.FullName));
			var nested = await Run(launcher, Path.Combine(project.FullName, "src"), "--info");
			Assert.That(nested.ExitCode, Is.Zero, nested.Error);
			Assert.That(nested.Output, Does.Contain(manifest));
			Assert.That(clis.Output.Contains('\u001b'), Is.False);
			var sdks = await Run(launcher, fixture.FullName, "--list-sdks");
			Assert.That(sdks.ExitCode, Is.Zero, sdks.Error);
			Assert.That(sdks.Output, Does.Contain("sdk"));
			var build = await Run(launcher, fixture.FullName, "build", project.Name, "--configuration", "Release");
			Assert.That(build.ExitCode, Is.Zero, build.Error);
			Assert.That(File.Exists(Path.Combine(project.FullName, "build", "release", "app.hpbc")), Is.True);

			var lockedInfo = await Run(launcher, project.FullName, "--info");
			Assert.That(lockedInfo.ExitCode, Is.Zero, lockedInfo.Error);
			Assert.That(lockedInfo.Output, Does.Contain("Locked").And.Contain(ProjectManifest.Load(project.FullName).Sdk)
				.And.Match(@"Lock +hotpotato\.lock"));

			// A selected executable that cannot initialize returns its own failure, rather than using the launcher.
			var selectedDll = Path.Combine(Path.GetDirectoryName(compatible)!, "hotpotato.dll");
			File.Move(selectedDll, selectedDll + ".disabled");
			var broken = await Run(launcher, project.FullName, "build");
			Assert.That(broken.ExitCode, Is.Not.Zero);
			var pinnedSource = Path.Combine(project.FullName, "src", "Main.hp");
			var pinnedCompile = await Run(launcher, project.FullName, "compile", pinnedSource);
			Assert.That(pinnedCompile.ExitCode, Is.Not.Zero);
			var pinnedVersion = await Run(launcher, project.FullName, "--version");
			Assert.That(pinnedVersion.Output.Trim(), Is.EqualTo(CliSelector.CurrentVersion));

			// The packaged selector cannot silently fall back to an alpha for an unpinned project.
			File.WriteAllText(manifest, generated.Split("[toolchain]")[0]);
			var alphaOnly = fixture.CreateSubdirectory("other").CreateSubdirectory("versions");
			var alphaLauncher = CopyCli(alphaOnly, "99.0.0-alpha.1");
			var failed = await Run(alphaLauncher, project.FullName, "build");
			Assert.That(failed.ExitCode, Is.Not.Zero);
			Assert.That(failed.Error, Does.Contain("No installed CLI satisfies").And.Contain("0.0-alpha.1")
				.And.Not.Contain("Installed CLI versions:"));
			Assert.That(ToolchainDocument.Read(manifest), Is.Null);
			var unresolved = await Run(alphaLauncher, project.FullName, "--info");
			Assert.That(unresolved.ExitCode, Is.Zero, unresolved.Error);
			Assert.That(unresolved.Output, Does.Match(@"CLI +Unavailable").And.Match(@"SDK +Unavailable")
				.And.Contain(manifest).And.Contain("Latest major \u00b7 Pre \u2717"));
			Assert.That(unresolved.Output.Contains('\u001b'), Is.False);
			var listInside = await Run(alphaLauncher, project.FullName, "--list-clis");
			Assert.That(listInside.ExitCode, Is.Zero, listInside.Error);
			Assert.That(listInside.Output, Does.Contain("99.0.0-alpha.1"));
			var versionInside = await Run(alphaLauncher, project.FullName, "--version");
			Assert.That(versionInside.ExitCode, Is.Zero, versionInside.Error);
			Assert.That(versionInside.Output.Trim(), Is.EqualTo(CliSelector.CurrentVersion));
			var help = await Run(alphaLauncher, project.FullName, "build", "--help");
			Assert.That(help.ExitCode, Is.Zero, help.Error);
			var sourceFile = Path.Combine(project.FullName, "src", "Standalone.hp");
			File.WriteAllText(sourceFile, "public i32 StandaloneAnswer() { return 42; }\n");
			var standaloneCompile = await Run(alphaLauncher, project.FullName, "compile", sourceFile);
			Assert.That(standaloneCompile.ExitCode, Is.Zero, standaloneCompile.Error);
			var standaloneFormat = await Run(alphaLauncher, project.FullName, "format", sourceFile);
			Assert.That(standaloneFormat.ExitCode, Is.Zero, standaloneFormat.Error);
			ToolchainDocument.PinCli(manifest, "99.0.0-alpha.1");
			Assert.That(ToolchainDocument.Read(manifest)?.Cli, Is.EqualTo("99.0.0-alpha.1"));
			var pinnedBuild = await Run(alphaLauncher, project.FullName, "build");
			Assert.That(pinnedBuild.ExitCode, Is.Zero, pinnedBuild.Error);
			File.WriteAllText(manifest, generated.Split("[toolchain]")[0] +
			                            "\n[toolchain]\ncli = \"0.0.1\"\n");
			var unavailablePin = await Run(alphaLauncher, project.FullName, "compile", sourceFile);
			Assert.That(unavailablePin.ExitCode, Is.Zero, unavailablePin.Error);
			var standalone = await Run(alphaLauncher, fixture.FullName, "--version");
			Assert.That(standalone.ExitCode, Is.Zero, standalone.Error);
		}
		finally
		{
			fixture.Delete(true);
		}
	}

	[Test]
	public async Task InfoChecksSdkAgainstResolvedCompilerRatherThanLauncher()
	{
		var fixture = Directory.CreateTempSubdirectory("hp-cli-sdk-compatibility-");
		try
		{
			var installed = fixture.CreateSubdirectory("versions");
			const string compilerRange = ">=1.2.3 <2.0.0";
			var launcher = CopyCli(installed, CliSelector.CurrentVersion, compilerRange);
			_ = CopyCli(installed, "1.2.3+12345678", compilerRange);
			var created = await Run(launcher, fixture.FullName, "new", "app");
			Assert.That(created.ExitCode, Is.Zero, created.Error);
			var project = Path.Combine(fixture.FullName, "app");
			var manifest = Path.Combine(project, ProjectManifest.FileName);
			ToolchainDocument.PinCli(manifest, "1.2.3");
			var info = await Run(launcher, project, "--info");
			Assert.That(info.ExitCode, Is.Zero, info.Error);
			Assert.That(info.Output, Does.Match(@"CLI +1\.2\.3\+12345678")
				.And.Contain("Latest compatible").And.Not.Contain(compilerRange));
		}
		finally
		{
			fixture.Delete(true);
		}
	}

	[TestCase("")]
	[TestCase("# Keep this comment\n[toolchain]\nallow-prerelease = false\nroll-forward = \"latestMajor\"\n")]
	[TestCase("# Keep this comment\ntoolchain = { allow-prerelease = false, roll-forward = \"latestMajor\" }\n")]
	[TestCase("# Keep this comment\ntoolchain.allow-prerelease = false\ntoolchain.roll-forward = \"latestMajor\"\n")]
	public void PinsCliWithoutRewritingOtherManifestSettings(string toolchain)
	{
		var fixture = Directory.CreateTempSubdirectory("hp-cli-pin-");
		try
		{
			var manifest = Path.Combine(fixture.FullName, ProjectManifest.FileName);
			var project = "[project]\nname = \"example\" # Retain this comment\n";
			File.WriteAllText(manifest, toolchain + project);
			ToolchainDocument.PinCli(manifest, "0.1.0-alpha.49+12345678");
			var settings = ToolchainDocument.Read(manifest)!;
			Assert.That(settings.Cli, Is.EqualTo("0.1.0-alpha.49+12345678"));
			Assert.That(CliVersionPolicy.FromSettings(settings, manifest).RollForward, Is.EqualTo(RollForward.Disable));
			Assert.That(File.ReadAllText(manifest), Does.Contain(project));
			if (toolchain.Length != 0)
				Assert.That(File.ReadAllText(manifest), Does.Contain("# Keep this comment"));

			Assert.Throws<ProjectException>(() => ToolchainDocument.PinCli(manifest, "0.1.0-alpha.50"));
		}
		finally
		{
			fixture.Delete(true);
		}
	}

	private static string CopyCli(DirectoryInfo versions, string version, string? compilerRange = null)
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

		if (compilerRange is not null)
		{
			const string relative = "sdk/COMPILER";
			var destination = Path.Combine(release.FullName, relative);
			File.WriteAllText(destination, compilerRange);
			files.Add(new { path = relative, sha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(destination))), });
		}

		File.WriteAllText(Path.Combine(release.FullName, "release.json"), JsonSerializer.Serialize(new { files, }));

		var executable = Path.Combine(bin.FullName, OperatingSystem.IsWindows() ? "hotpotato.exe" : "hotpotato");
		if (!OperatingSystem.IsWindows())
			File.SetUnixFileMode(executable, File.GetUnixFileMode(Path.Combine(source.FullName, "hotpotato")));

		return executable;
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
