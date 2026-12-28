using NUnit.Framework;

namespace HotPotato.Cli.Tests;

public sealed class ProjectBuildTests
{
	[Test]
	public async Task BuildsCurrentDirectoryAndReportsActualDiagnosticFile()
	{
		var fixture = Directory.CreateTempSubdirectory("hp-project-cli-");

		try
		{
			var source = fixture.CreateSubdirectory("src");
			var version = await CliProcess.Run("--version");
			Assert.That(version.ExitCode, Is.Zero, version.Error);
			var sdk = version.Output.Trim().Split('+')[0];
			File.WriteAllText(Path.Combine(fixture.FullName, "hotpotato.toml"),
				$"[project]\nname = \"example\"\nversion = \"0.1.0\"\n" +
				$"sdk = \"{sdk}\"\ntype = \"application\"\nnamespace = \"Example\"");
			var main = Path.Combine(source.FullName, "Main.hp");
			File.WriteAllText(main, "public i32 Answer() { return 42; }");
			var noEntry = await CliProcess.RunInDirectory(fixture.FullName, "build");
			Assert.That(noEntry.ExitCode, Is.EqualTo(1));
			Assert.That(noEntry.Error, Does.Contain("entry point"));

			File.WriteAllText(main,
				"import Core.Components; class Root : StatelessComponent { " +
				"protected override List<ComponentDescription> DescribeChildren() { return []; } } " +
				"[EntryPoint, NonBlocking] public ComponentDescription Start() { return new Root(); } " +
				"[NonBlocking] public i32 Answer() { return Value(); }");
			var value = Path.Combine(source.FullName, "Value.hp");
			File.WriteAllText(value, "internal i32 Value() { return 42; }");
			var result = await CliProcess.RunInDirectory(fixture.FullName, "build");
			Assert.That(result.ExitCode, Is.Zero, result.Error);
			var image = Path.Combine(fixture.FullName, "build", "debug", "example.hpbc");
			Assert.That(File.Exists(image), Is.True);
			Assert.That(File.ReadAllText(Path.ChangeExtension(image, ".map.json")), Does.Contain("src/Value.hp"));
			var previous = File.ReadAllBytes(image);

			File.WriteAllText(value, "internal i32 Value() { return missing; }");
			var invalid = await CliProcess.RunInDirectory(fixture.FullName, "build");
			Assert.That(invalid.ExitCode, Is.EqualTo(1));
			Assert.That(invalid.Error, Does.Contain("HP2004").And.Contain("Value.hp"));
			Assert.That(File.ReadAllBytes(image), Is.EqualTo(previous));
		}
		finally
		{
			fixture.Delete(true);
		}
	}
}
