using NUnit.Framework;

namespace HotPotato.Cli.Tests;

public sealed class CompletionTests
{
	[TestCase("ne", "new")]
	[TestCase("new demo --tar", "--target")]
	[TestCase("package a", "add")]
	[TestCase("package r", "remove")]
	[TestCase("package add lib --g", "--git")]
	[TestCase("de", "device")]
	[TestCase("de", "dev")]
	[TestCase("dev to", "tokens")]
	[TestCase("dev ir --", "--help")]
	[TestCase("device se", "setup")]
	[TestCase("device li", "list")]
	[TestCase("device setup --po", "--port")]
	[TestCase("upload --tr", "--trace-protocol")]
	[TestCase("upload --fu", "--full")]
	[TestCase("watch --fu", "--full")]
	[TestCase("watch --res", "--restart")]
	[TestCase("watch --tr", "--trace-protocol")]
	[TestCase("watch --dev", "--device-only")]
	[TestCase("device wifi configure --w", "--wait")]
	[TestCase("device time of", "offset")]
	[TestCase("invoke --tr", "--trace-protocol")]
	[TestCase("run --", "--help")]
	public async Task CompletesCommandsAndOptions(string input, string expected)
	{
		var result = await CliProcess.Run("__complete", input);

		Assert.That(result.ExitCode, Is.Zero, result.Error);
		Assert.That(result.Output, Does.Contain(expected));
	}

	[Test]
	public async Task HelpUsesStablePlaceholdersAndCompletesOnlySupportedFiles()
	{
		var fixture = Directory.CreateTempSubdirectory("hotpotato-completion-");

		try
		{
			File.WriteAllText(Path.Combine(fixture.FullName, "Source.hp"), "");
			File.WriteAllText(Path.Combine(fixture.FullName, "Compiled.hpbc"), "");
			File.WriteAllText(Path.Combine(fixture.FullName, "Install.ps1"), "");
			var help = await CliProcess.RunInDirectory(fixture.FullName, "help");
			Assert.That(help.ExitCode, Is.Zero, help.Error);
			Assert.That(help.Output,
				Does.Contain("dev")
					.And.Not.Contain("tokens <file>")
					.And.Not.Contain("Install.ps1")
					.And.Not.Contain("Source.hp"));
			var devHelp = await CliProcess.RunInDirectory(fixture.FullName, "help", "dev");
			Assert.That(devHelp.Output,
				Does.Contain("tokens <file>").And.Not.Contain("Install.ps1").And.Not.Contain("Source.hp"));

			foreach (var command in new[] { "run", "upload", "watch", "format", })
			{
				var projectHelp = await CliProcess.RunInDirectory(fixture.FullName, command, "--help");
				Assert.That(projectHelp.Output, Does.Contain("project-or-file").And.Not.Contain("<file>"));
			}

			foreach (var command in new[] { "build", "restore", })
			{
				var projectHelp = await CliProcess.RunInDirectory(fixture.FullName, command, "--help");
				Assert.That(projectHelp.Output, Does.Contain("<project>").And.Not.Contain("<file>"));
			}

			var deviceHelp = await CliProcess.RunInDirectory(fixture.FullName, "help", "device", "setup");
			Assert.That(deviceHelp.Output, Does.Contain("--port <port>"));

			var completion = await CliProcess.RunInDirectory(fixture.FullName, "__complete", "compile ");
			Assert.That(completion.Output,
				Does.Contain("Source.hp").And.Not.Contain("Install.ps1").And.Not.Contain("Compiled.hpbc"));

			var upload = await CliProcess.RunInDirectory(fixture.FullName, "__complete", "upload ");
			Assert.That(upload.Output,
				Does.Contain("Source.hp").And.Contain("Compiled.hpbc").And.Not.Contain("Install.ps1"));
		}
		finally
		{
			Directory.Delete(fixture.FullName, true);
		}
	}
}
