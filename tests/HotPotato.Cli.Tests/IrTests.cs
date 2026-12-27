using NUnit.Framework;

namespace HotPotato.Cli.Tests;

public sealed class IrTests
{
	[Test]
	public async Task CompilesFibonacciAndPrintsTypedControlFlow()
	{
		var file = Path.Combine(TestContext.CurrentContext.TestDirectory, "Examples", "basics", "Fibonacci.hp");
		var result = await CliProcess.Run("ir", file);
		Assert.That(result.ExitCode, Is.Zero, result.Error);
		Assert.That(result.Output, Does.Contain("const TenthFibonacci: u64 = 55"));
		Assert.That(result.Output, Does.Contain("function Fibonacci(%0(index): u32) -> u64"));
		Assert.That(result.Output, Does.Contain("branch"));
		Assert.That(result.Output, Does.Contain("jump bb"));
	}
}
