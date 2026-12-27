using NUnit.Framework;

namespace HotPotato.Cli.Tests;

public sealed class WatchTests
{
	[Test]
	public async Task MissingSourceFailsBeforeOpeningSerialPort()
	{
		var source = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".hp");
		var result = await CliProcess.Run("watch", source, "--port", "unavailable");

		Assert.That(result.ExitCode, Is.EqualTo(1));
		Assert.That(result.Error, Does.Contain("Watch requires an existing .hp source file."));
	}

	[Test]
	public async Task ArgumentsRequireInvocation()
	{
		var source = Path.Combine(TestContext.CurrentContext.TestDirectory, "Examples", "basics", "Fibonacci.hp");
		var result = await CliProcess.Run("watch", source, "--port", "unavailable", "--arg", "10");

		Assert.That(result.ExitCode, Is.EqualTo(1));
		Assert.That(result.Error, Does.Contain("--arg requires --invoke."));
	}
}
