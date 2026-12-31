using NUnit.Framework;

namespace HotPotato.Cli.Tests;

public sealed class NewProjectTests
{
	[TestCase(null)]
	[TestCase("lilygo-t5-v2-4-q299-a")]
	public async Task ScaffoldsAndRunsApplication(string? target)
	{
		var fixture = Directory.CreateTempSubdirectory("hp-new-");

		try
		{
			string[] arguments = target is null
				? ["new", "demo-clock"]
				: ["new", "demo-clock", "--target", target];
			var result = await CliProcess.RunInDirectory(fixture.FullName, arguments);
			Assert.That(result.ExitCode, Is.Zero, result.Error);
			var root = Path.Combine(fixture.FullName, "demo-clock");
			var manifest = File.ReadAllText(Path.Combine(root, "hotpotato.toml"));
			Assert.That(manifest, Does.Not.Contain("name =").And.Not.Contain("namespace =").And.Not.Contain("type ="));
			if (target is not null)
				Assert.That(manifest, Does.Contain($"target = \"{target}\""));
			else
				Assert.That(manifest, Does.Not.Contain("target ="));

			Assert.That(File.Exists(Path.Combine(root, "src", "Main.hp")), Is.True);
			Assert.That(File.ReadAllText(Path.Combine(root, ".gitignore")), Does.Contain("build/"));
			var build = await CliProcess.RunInDirectory(root, "build");
			Assert.That(build.ExitCode, Is.Zero, build.Error);
			Assert.That(File.Exists(Path.Combine(root, "build", "debug", "demo-clock.hpbc")), Is.True);
			var run = await CliProcess.RunInDirectory(root, "run", "DemoClock.Answer");
			Assert.That(run.ExitCode, Is.Zero, run.Error);
			Assert.That(run.Output.Trim(), Is.EqualTo("42"));
		}
		finally
		{
			fixture.Delete(true);
		}
	}

	[Test]
	public async Task RejectsExistingDirectoryInvalidNameAndUnsupportedTarget()
	{
		var fixture = Directory.CreateTempSubdirectory("hp-new-");

		try
		{
			var existing = fixture.CreateSubdirectory("existing");
			File.WriteAllText(Path.Combine(existing.FullName, "keep.txt"), "keep");
			var collision = await CliProcess.RunInDirectory(fixture.FullName, "new", "existing");
			Assert.That(collision.ExitCode, Is.Not.Zero);
			Assert.That(File.ReadAllText(Path.Combine(existing.FullName, "keep.txt")), Is.EqualTo("keep"));
			Assert.That(existing.GetFiles().Length, Is.EqualTo(1));
			var invalid = await CliProcess.RunInDirectory(fixture.FullName, "new", "../escape");
			Assert.That(invalid.ExitCode, Is.Not.Zero);
			var invalidLine = await CliProcess.RunInDirectory(fixture.FullName, "new", "invalid\n");
			Assert.That(invalidLine.ExitCode, Is.Not.Zero);
			var badTarget = await CliProcess.RunInDirectory(fixture.FullName, "new", "bad-target", "--target", "missing");
			Assert.That(badTarget.ExitCode, Is.Not.Zero);
			Assert.That(Directory.Exists(Path.Combine(fixture.FullName, "bad-target")), Is.False);
		}
		finally
		{
			fixture.Delete(true);
		}
	}
}
