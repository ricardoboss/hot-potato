using NUnit.Framework;

namespace HotPotato.Cli.Tests;

public sealed class RunTests
{
	[Test]
	public async Task InvalidSourceReportsCompilerErrorBeforeStartingVm()
	{
		var source = Path.GetTempFileName();

		try
		{
			await File.WriteAllTextAsync(source, "public u32 Answer() { return 42 }");
			var result = await CliProcess.Run("run", source, "Answer");

			Assert.That(result.ExitCode, Is.EqualTo(1));
			Assert.That(result.Error, Does.Contain("HP1002"));
		}
		finally
		{
			File.Delete(source);
		}
	}
}
