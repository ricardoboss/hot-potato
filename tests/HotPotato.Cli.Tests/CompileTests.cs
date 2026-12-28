using NUnit.Framework;

namespace HotPotato.Cli.Tests;

public sealed class CompileTests
{
	[Test]
	public async Task EmitsBytecodeForFibonacci()
	{
		var source = Path.Combine(TestContext.CurrentContext.TestDirectory, "Examples", "basics", "Fibonacci.hp");
		var output = Path.GetTempFileName();

		try
		{
			var result = await CliProcess.Run("compile", source, "--output", output);
			Assert.That(result.ExitCode, Is.Zero, result.Error);
			Assert.That(File.ReadAllBytes(output)[..4], Is.EqualTo((byte[])[.. "HPBC"u8]));
		}
		finally
		{
			File.Delete(output);
		}
	}

	[Test]
	public async Task DoesNotEmitInvalidSource()
	{
		var source = Path.GetTempFileName();
		var output = Path.ChangeExtension(source, ".hpbc");

		try
		{
			await File.WriteAllTextAsync(source, "string F() { return \"hello\"; }");
			var result = await CliProcess.Run("compile", source, "--output", output);
			Assert.That(result.ExitCode, Is.EqualTo(1));
			Assert.That(result.Error, Does.Contain("HP2001"));
			Assert.That(File.Exists(output), Is.False);
		}
		finally
		{
			File.Delete(source);
			File.Delete(output);
		}
	}
}
