using NUnit.Framework;

namespace HotPotato.Cli.Tests;

public sealed class CompletionTests
{
	[TestCase("dev", "device")]
	[TestCase("device se", "setup")]
	[TestCase("device li", "list")]
	[TestCase("device setup --po", "--port")]
	[TestCase("upload --tr", "--trace-protocol")]
	[TestCase("watch --tr", "--trace-protocol")]
	[TestCase("invoke --tr", "--trace-protocol")]
	[TestCase("run --", "--help")]
	public async Task CompletesCommandsAndOptions(string input, string expected)
	{
		var result = await CliProcess.Run("__complete", input);

		Assert.That(result.ExitCode, Is.Zero, result.Error);
		Assert.That(result.Output, Does.Contain(expected));
	}
}
