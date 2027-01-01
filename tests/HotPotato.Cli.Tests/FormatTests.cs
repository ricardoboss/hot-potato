using HotPotato.Compiler;
using NUnit.Framework;

namespace HotPotato.Cli.Tests;

public sealed class FormatTests
{
	[Test]
	public async Task FormatsProjectSourcesAndExplicitFilesWithoutRestoringDependencies()
	{
		var fixture = Directory.CreateTempSubdirectory("hp-format-project-");
		try
		{
			var src = fixture.CreateSubdirectory("src");
			var nested = src.CreateSubdirectory("Nested");
			var ignored = src.CreateSubdirectory("Generated");
			File.WriteAllText(Path.Combine(fixture.FullName, "hotpotato.toml"),
				$$"""
				[project]
				name = "example"
				version = "0.1.0"
				sdk = "{{SdkSnapshot.Bundled.Version}}"
				type = "library"
				namespace = "Example"
				[sources]
				exclude = ["Generated/**"]
				[dependencies]
				missing = { path = "../missing" }
				""");
			const string original = "i32 F(){\nreturn 1;\n}";
			const string formatted = "i32 F() {\n    return 1;\n}";
			var first = Path.Combine(src.FullName, "First.hp");
			var second = Path.Combine(nested.FullName, "Second.hp");
			var excluded = Path.Combine(ignored.FullName, "Excluded.hp");
			foreach (var path in new[] { first, second, excluded, })
				File.WriteAllText(path, original);

			var check = await CliProcess.RunInDirectory(fixture.FullName, "format", "--check");
			Assert.That(check.ExitCode, Is.EqualTo(1));
			Assert.That(check.Error, Does.Contain("First.hp").And.Contain("Second.hp").And.Not.Contain("Excluded.hp"));
			var write = await CliProcess.RunInDirectory(fixture.FullName, "format", "--write");
			Assert.That(write.ExitCode, Is.Zero, write.Error);
			Assert.That(File.ReadAllText(first), Is.EqualTo(formatted));
			Assert.That(File.ReadAllText(second), Is.EqualTo(formatted));
			Assert.That(File.ReadAllText(excluded), Is.EqualTo(original));
			Assert.That(File.Exists(Path.Combine(fixture.FullName, "hotpotato.lock")), Is.False);
			Assert.That((await CliProcess.RunInDirectory(fixture.FullName, "format", "--check")).ExitCode, Is.Zero);

			File.WriteAllText(first, original);
			File.WriteAllText(second, original);
			Assert.That((await CliProcess.Run("format", "--write", first, second)).ExitCode, Is.Zero);
			Assert.That(File.ReadAllText(first), Is.EqualTo(formatted));
			Assert.That(File.ReadAllText(second), Is.EqualTo(formatted));
		}
		finally
		{
			fixture.Delete(recursive: true);
		}
	}

	[Test]
	public async Task FormatsOnlyWithExplicitWrite()
	{
		var path = Path.GetTempFileName();

		try
		{
			const string input = "i32 F(){\nreturn 1;\n}";
			await File.WriteAllTextAsync(path, input);
			var preview = await CliProcess.Run("format", path);
			Assert.That(preview.ExitCode, Is.Zero, preview.Error);
			Assert.That(preview.Output, Does.Contain("    return 1;"));
			Assert.That(await File.ReadAllTextAsync(path), Is.EqualTo(input));

			var check = await CliProcess.Run("format", path, "--check");
			Assert.That(check.ExitCode, Is.EqualTo(1));
			var write = await CliProcess.Run("format", path, "--write");
			Assert.That(write.ExitCode, Is.Zero, write.Error);
			Assert.That(await File.ReadAllTextAsync(path), Is.EqualTo("i32 F() {\n    return 1;\n}"));
			Assert.That((await CliProcess.Run("format", path, "--check")).ExitCode, Is.Zero);
		}
		finally
		{
			File.Delete(path);
		}
	}
}
