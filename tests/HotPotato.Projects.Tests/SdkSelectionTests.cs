using System.Security.Cryptography;
using System.Text.Json;
using HotPotato.Compiler;
using NUnit.Framework;

namespace HotPotato.Projects.Tests;

public sealed class SdkSelectionTests
{
	[Test]
	public void SelectsAcrossDependenciesAndPinsExactSdkUntilUpdate()
	{
		var fixture = Directory.CreateTempSubdirectory("hp-installed-sdks-");

		try
		{
			var versions = Directory.CreateDirectory(Path.Combine(fixture.FullName, "versions")).FullName;
			_ = Install(versions, "1.1.0", "Older");
			var pinned = Install(versions, "1.2.0", "Selected");
			_ = Install(versions, "1.3.0", "TooNew");
			var app = Project(fixture.FullName, "app", "application", ">=1.0.0 <2.0.0",
				"[dependencies]\nlib = { path = \"../lib\" }");
			_ = Project(fixture.FullName, "lib", "library", ">=1.0.0 <1.3.0");
			File.WriteAllText(Path.Combine(app, "src", "Main.hp"),
				"import TestSdk; public i32 Main() { return Selected(); }");
			var resolver = new ProjectResolver(installedVersionsDirectory: versions);
			var graph = resolver.Restore(app);
			Assert.That(graph.Sdk.Version, Is.EqualTo("1.2.0"));
			var result = new CompilerService(sdk: graph.Sdk).Compile(graph.ReadSources());
			Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));

			var replacement = Install(versions, "1.2.1", "Selected");
			Assert.That(resolver.ReadSnapshot(app).Sdk.Hash, Is.EqualTo(graph.Sdk.Hash));
			Assert.That(resolver.Restore(app).Sdk.Version, Is.EqualTo("1.2.0"));
			Assert.That(resolver.Restore(app, update: true).Sdk.Version, Is.EqualTo("1.2.1"));
			File.Delete(Path.Combine(replacement, "release.json"));
			Assert.That(() => resolver.Restore(app),
				Throws.TypeOf<ProjectException>().With.Message.Contains("Locked SDK 1.2.1"));
			Assert.That(resolver.Restore(app, update: true).Sdk.Version, Is.EqualTo("1.2.0"));

			File.AppendAllText(Path.Combine(pinned, "sdk", "TestSdk.hp"), "// corrupt");
			Assert.That(() => resolver.ReadSnapshot(app),
				Throws.TypeOf<ProjectException>().With.Message.Contains("checksum mismatch"));
		}
		finally
		{
			ProjectTests.DeleteFixture(fixture);
		}
	}

	[Test]
	public void RefreshesOnlyIncompatibleLocksWithoutWritingFromSnapshots()
	{
		var fixture = Directory.CreateTempSubdirectory("hp-sdk-lock-refresh-");
		try
		{
			var versions = Directory.CreateDirectory(Path.Combine(fixture.FullName, "versions")).FullName;
			_ = Install(versions, "1.1.0", "Old");
			_ = Install(versions, "1.2.0", "Compatible");
			var newest = Install(versions, "1.3.0", "New");
			var app = Project(fixture.FullName, "app", "application", "1.1.0",
				"[dependencies]\nlib = { path = \"../lib\" }");
			_ = Project(fixture.FullName, "lib", "library", ">=1.0.0 <1.3.0");
			var resolver = new ProjectResolver(installedVersionsDirectory: versions);
			var locked = resolver.Restore(app);
			Assert.That(locked.Sdk.Version, Is.EqualTo("1.1.0"));
			var lockPath = Path.Combine(app, ProjectManifest.LockFileName);
			var previous = File.ReadAllText(lockPath);

			_ = Project(fixture.FullName, "app", "application", ">=1.0.0 <2.0.0",
				"[dependencies]\nlib = { path = \"../lib\" }");
			Assert.That(resolver.ReadSnapshot(app).SdkLocked, Is.True);
			Assert.That(resolver.Restore(app).Sdk.Version, Is.EqualTo("1.1.0"));
			Assert.That(File.ReadAllText(lockPath), Is.EqualTo(previous));

			_ = Project(fixture.FullName, "app", "application", ">=1.2.0 <2.0.0",
				"[dependencies]\nlib = { path = \"../lib\" }");
			var snapshot = resolver.ReadSnapshot(app);
			Assert.That(snapshot.Sdk.Version, Is.EqualTo("1.2.0"));
			Assert.That(snapshot.SdkLocked, Is.False);
			Assert.That(snapshot.SdkLockSource, Is.Null);
			Assert.That(File.ReadAllText(lockPath), Is.EqualTo(previous));
			Assert.That(resolver.Restore(app).Sdk.Version, Is.EqualTo("1.2.0"));
			Assert.That(resolver.ReadSnapshot(app).SdkLockSource, Is.EqualTo(lockPath));
			Assert.That(File.ReadAllText(lockPath), Is.Not.EqualTo(previous));

			_ = Project(fixture.FullName, "lib", "library", ">=1.3.0 <2.0.0");
			Assert.That(resolver.ReadSnapshot(app).Sdk.Version, Is.EqualTo("1.3.0"));
			Assert.That(resolver.Restore(app).Sdk.Version, Is.EqualTo("1.3.0"));
			var refreshed = File.ReadAllText(lockPath);
			_ = Project(fixture.FullName, "lib", "library", "2.0.0");
			Assert.That(() => resolver.Restore(app),
				Throws.TypeOf<ProjectException>().With.Message.Contains("No installed SDK satisfies"));
			Assert.That(File.ReadAllText(lockPath), Is.EqualTo(refreshed));

			_ = Project(fixture.FullName, "lib", "library", "1.2.0");
			File.Delete(Path.Combine(newest, "release.json"));
			Assert.That(() => resolver.ReadSnapshot(app),
				Throws.TypeOf<ProjectException>().With.Message.Contains("Locked SDK 1.3.0"));
			Assert.That(File.ReadAllText(lockPath), Is.EqualTo(refreshed));
			Assert.That(resolver.Restore(app, update: true).Sdk.Version, Is.EqualTo("1.2.0"));
		}
		finally
		{
			ProjectTests.DeleteFixture(fixture);
		}
	}

	[Test]
	public void SelectsExplicitPrereleasesAndRejectsSameVersionWithDifferentContents()
	{
		var fixture = Directory.CreateTempSubdirectory("hp-sdk-prerelease-");

		try
		{
			var versions = Directory.CreateDirectory(Path.Combine(fixture.FullName, "versions")).FullName;
			_ = Install(versions, "1.2.0-alpha.1", "Older");
			_ = Install(versions, "1.2.0-alpha.2", "Selected");
			var app = Project(fixture.FullName, "app", "application", ">=1.2.0-alpha.1 <1.2.0");
			var resolver = new ProjectResolver(installedVersionsDirectory: versions);
			Assert.That(resolver.ReadSnapshot(app).Sdk.Version, Is.EqualTo("1.2.0-alpha.2"));
			_ = Install(versions, "1.2.0-alpha.2", "Conflicting", "-duplicate");
			Assert.That(() => resolver.ReadSnapshot(app),
				Throws.TypeOf<ProjectException>().With.Message.Contains("conflicting contents"));
		}
		finally
		{
			ProjectTests.DeleteFixture(fixture);
		}
	}

	[Test]
	public void UsesOnlyTargetsFromSelectedSdk()
	{
		var fixture = Directory.CreateTempSubdirectory("hp-sdk-target-");

		try
		{
			var versions = Directory.CreateDirectory(Path.Combine(fixture.FullName, "versions")).FullName;
			_ = Install(versions, "1.2.0", "Older", target: true);
			_ = Install(versions, "1.3.0", "Newer");
			var app = Project(fixture.FullName, "app", "application", "1.2.0", "target = \"test-board\"");
			File.WriteAllText(Path.Combine(app, "src", "Main.hp"),
				"import TestDevice; public i32 Main() { return TargetValue(); }");
			var resolver = new ProjectResolver(installedVersionsDirectory: versions);
			var graph = resolver.Restore(app);
			Assert.That(graph.ResolveTarget(), Is.EqualTo("test-board"));
			var result = new CompilerService(graph.ResolveTarget(), graph.Sdk).Compile(graph.ReadSources());
			Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));

			_ = Project(fixture.FullName, "other", "application", "1.3.0", "target = \"test-board\"");
			Assert.That(() => resolver.ReadSnapshot(Path.Combine(fixture.FullName, "other")),
				Throws.TypeOf<ProjectException>().With.Message.Contains("unknown target 'test-board'"));
		}
		finally
		{
			ProjectTests.DeleteFixture(fixture);
		}
	}

	[Test]
	public void SelectsStandaloneSdkAlongsideToolchainsAndHonorsLock()
	{
		var fixture = Directory.CreateTempSubdirectory("hp-standalone-sdk-");

		try
		{
			var versions = Directory.CreateDirectory(Path.Combine(fixture.FullName, "versions")).FullName;
			var standalone = Directory.CreateDirectory(Path.Combine(fixture.FullName, "sdks")).FullName;
			_ = Install(versions, "1.1.0", "Older");
			var app = Project(fixture.FullName, "app", "application", ">=1.0.0 <2.0.0");
			var resolver = new ProjectResolver(installedVersionsDirectory: versions);
			var original = resolver.Restore(app);
			var independent = Install(standalone, "1.2.0", "Standalone");
			Assert.That(resolver.Restore(app).Sdk.Hash, Is.EqualTo(original.Sdk.Hash));
			var updated = resolver.Restore(app, update: true);
			Assert.That(updated.Sdk.Version, Is.EqualTo("1.2.0"));
			Assert.That(updated.Sdk.Location, Is.EqualTo(Path.Combine(independent, "sdk")));

			_ = Install(versions, "1.2.0", "Standalone");
			Assert.That(resolver.Restore(app, update: true).Sdk.Hash, Is.EqualTo(updated.Sdk.Hash));
			_ = Install(versions, "1.3.0", "Conflicting");
			_ = Install(standalone, "1.3.0", "Different");
			Assert.That(() => resolver.Restore(app, update: true),
				Throws.TypeOf<ProjectException>().With.Message.Contains("conflicting contents"));
		}
		finally
		{
			ProjectTests.DeleteFixture(fixture);
		}
	}

	[Test]
	public void DiscoversStandaloneSdkWithoutInstalledToolchainDirectory()
	{
		var fixture = Directory.CreateTempSubdirectory("hp-only-sdk-");

		try
		{
			var standalone = Directory.CreateDirectory(Path.Combine(fixture.FullName, "sdks")).FullName;
			_ = Install(standalone, "1.2.0", "Standalone");
			var app = Project(fixture.FullName, "app", "application", "1.2.0");
			var resolver = new ProjectResolver(installedVersionsDirectory: Path.Combine(fixture.FullName, "versions"));
			Assert.That(resolver.ReadSnapshot(app).Sdk.Version, Is.EqualTo("1.2.0"));
		}
		finally
		{
			ProjectTests.DeleteFixture(fixture);
		}
	}

	[Test]
	public void ReadsNamespaceAndProjectDocsFromTheVerifiedSdkSnapshot()
	{
		var fixture = Directory.CreateTempSubdirectory("hp-sdk-docs-");
		try
		{
			var directory = Install(fixture.FullName, "1.2.0", "Answer", documentation: true);
			var sdk = SdkSnapshot.ReadInstalled(directory)!;
			Assert.That(sdk.ProjectDocumentation, Is.EqualTo("SDK overview."));
			Assert.That(sdk.NamespaceDocumentation("TestSdk"), Is.EqualTo("Namespace documentation."));
			Assert.That(sdk.NamespaceDocumentation("Missing"), Is.Null);
			Assert.That(DocumentationFiles.SdkNamespacePath("../escape"), Is.Null);
			File.AppendAllText(Path.Combine(directory, "sdk/TestSdk.md"), "changed");
			Assert.That(() => SdkSnapshot.ReadInstalled(directory),
				Throws.TypeOf<InvalidDataException>().With.Message.Contains("checksum mismatch"));
		}
		finally
		{
			ProjectTests.DeleteFixture(fixture);
		}
	}

	private static string Install(
		string versions,
		string version,
		string function,
		string suffix = "",
		bool target = false,
		bool documentation = false)
	{
		var directory = Directory.CreateDirectory(Path.Combine(versions, version + suffix)).FullName;
		var sdk = Directory.CreateDirectory(Path.Combine(directory, "sdk")).FullName;
		File.WriteAllText(Path.Combine(sdk, "VERSION"), version);
		File.WriteAllText(Path.Combine(sdk, "TestSdk.hp"), $"public i32 {function}() {{ return 42; }}");
		if (target)
		{
			var targetDirectory = Directory.CreateDirectory(Path.Combine(sdk, "targets", "test-board")).FullName;
			File.WriteAllText(Path.Combine(sdk, "targets", "test-board.json"),
				"""{"schema":1,"id":"test-board","declarations":["TestDevice"]}""");
			File.WriteAllText(Path.Combine(targetDirectory, "TestDevice.hp"),
				"public i32 TargetValue() { return 7; }");
		}

		if (documentation)
		{
			File.WriteAllText(Path.Combine(sdk, "README.md"), "SDK overview.");
			File.WriteAllText(Path.Combine(sdk, "TestSdk.md"), "Namespace documentation.");
		}

		var files = Directory.GetFiles(sdk, "*", SearchOption.AllDirectories).Select(path => new
		{
			path = "sdk/" + Path.GetRelativePath(sdk, path).Replace('\\', '/'),
			sha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))),
		});
		File.WriteAllText(Path.Combine(directory, "release.json"), JsonSerializer.Serialize(new { files, }));

		return directory;
	}

	private static string Project(string root, string name, string type, string sdk, string extra = "")
	{
		var directory = Path.Combine(root, name);
		Directory.CreateDirectory(Path.Combine(directory, "src"));
		File.WriteAllText(Path.Combine(directory, ProjectManifest.FileName),
			$"[project]\nname = \"{name}\"\nversion = \"1.0.0\"\n" +
			$"type = \"{type}\"\nnamespace = \"{name}\"\nsdk = \"{sdk}\"\n{extra}");

		return directory;
	}
}
