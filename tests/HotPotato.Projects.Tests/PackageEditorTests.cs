using System.Diagnostics;
using NUnit.Framework;

namespace HotPotato.Projects.Tests;

public sealed class PackageEditorTests
{
	[TestCase("[dependencies]\nold = { path = '../old' } # keep old\n")]
	[TestCase("[dependencies.old]\npath = '../old'\n")]
	[TestCase("dependencies.old = { path = '../old' }\n")]
	[TestCase("dependencies = { old = { path = '../old' } }\n")]
	public void AddsAndRemovesWithoutRewritingUnrelatedManifestContent(string dependency)
	{
		var fixture = Directory.CreateTempSubdirectory("hp-package-");
		try
		{
			var root = fixture.FullName;
			Create(root, "old");
			Create(root, "new");
			var app = Create(root, "app", dependency);
			var file = Path.Combine(app, ProjectManifest.FileName);
			var resolver = new ProjectResolver(Path.Combine(root, "cache"), sdkVersion: "1.2.3");
			var editor = new PackageEditor(resolver);
			editor.Add(app, "new", new() { Path = "../new", });
			var updated = File.ReadAllText(file);
			Assert.That(updated, Does.Contain("# keep project").And.Contain("version = '0.1.0'"));
			Assert.That(resolver.ReadSnapshot(app).Projects.Select(project => project.Manifest.Name),
				Is.EquivalentTo(new[] { "app", "old", "new", }));
			Assert.That(() => editor.Add(app, "missing", new() { Path = "../missing", }),
				Throws.TypeOf<ProjectException>());
			Assert.That(File.ReadAllText(file), Is.EqualTo(updated));
			editor.Remove(app, "new");
			Assert.That(resolver.ReadSnapshot(app).Projects.Select(project => project.Manifest.Name),
				Is.EquivalentTo(new[] { "app", "old", }));
			editor.Remove(app, "old");
			Assert.That(resolver.ReadSnapshot(app).Projects.Select(project => project.Manifest.Name),
				Is.EqualTo(new[] { "app", }));
		}
		finally
		{
			ProjectTests.DeleteFixture(fixture);
		}
	}

	[Test]
	public void GitAddLocksAndRemovalPrunesCommit()
	{
		var fixture = Directory.CreateTempSubdirectory("hp-package-git-");
		try
		{
			var app = Create(fixture.FullName, "app");
			var library = Create(fixture.FullName, "lib");
			Git(library, "init", "-b", "main");
			Git(library, "add", ".");
			Git(library, "-c", "user.name=Test", "-c", "user.email=test@example.invalid",
				"-c", "commit.gpgsign=false", "commit", "-m", "Library");
			Git(library, "tag", "v0.1.0");
			var commit = Git(library, "rev-parse", "HEAD").Trim();
			var resolver = new ProjectResolver(Path.Combine(fixture.FullName, "cache"), sdkVersion: "1.2.3");
			var editor = new PackageEditor(resolver);
			editor.Add(app, "lib", new() { Git = "../lib", Tag = "v0.1.0", });
			var path = Path.Combine(app, ProjectManifest.LockFileName);
			Assert.That(File.ReadAllText(path), Does.Contain(commit));
			Assert.That(resolver.ReadSnapshot(app).Projects.Select(project => project.Manifest.Name),
				Is.EquivalentTo(new[] { "app", "lib", }));
			editor.Remove(app, "lib");
			Assert.That(File.ReadAllText(path), Does.Not.Contain(commit));
		}
		finally
		{
			ProjectTests.DeleteFixture(fixture);
		}
	}

	private static string Create(string root, string name, string dependency = "")
	{
		var path = Directory.CreateDirectory(Path.Combine(root, name));
		// Dotted and inline dependency declarations occur before the project table.
		var header = $"# keep project\n[project]\nname = '{name}'\nversion = '0.1.0'\nsdk = '1.2.3'\n" +
		             "type = 'library'\nnamespace = 'Fixture'\n";
		var manifest = dependency.StartsWith("dependencies", StringComparison.Ordinal)
			? dependency + header
			: header + dependency;
		File.WriteAllText(Path.Combine(path.FullName, ProjectManifest.FileName), manifest);
		path.CreateSubdirectory("src");
		File.WriteAllText(Path.Combine(path.FullName, "src", "Main.hp"), "public i32 F() { return 1; }");

		return path.FullName;
	}

	private static string Git(string directory, params string[] args)
	{
		var start = new ProcessStartInfo("git")
		{
			WorkingDirectory = directory,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			UseShellExecute = false,
		};
		foreach (var argument in args)
			start.ArgumentList.Add(argument);

		using var process = Process.Start(start)!;
		var output = process.StandardOutput.ReadToEnd();
		var error = process.StandardError.ReadToEnd();
		process.WaitForExit();
		Assert.That(process.ExitCode, Is.Zero, error);

		return output;
	}
}
