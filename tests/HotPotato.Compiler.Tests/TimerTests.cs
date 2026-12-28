using NUnit.Framework;

namespace HotPotato.Compiler.Tests;

public sealed class TimerTests
{
	[TestCase("Timer.hp")]
	[TestCase("DelayTimer.hp")]
	public void CompilesTypedTimerExamples(string example)
	{
		var source = File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory,
			"Examples",
			"device",
			example));
		var result = new CompilerService().Compile(source);
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		Assert.That(result.Program!.Functions.Any(function => function.ExternalContext), Is.True);
	}

	[Test]
	public void RejectsBlockingTimerCallback()
	{
		var source = File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory,
			"Examples",
			"device",
			"Timer.hp"));
		source = source.Replace("[NonBlocking]\n    void OnTick", "void OnTick");
		var result = new CompilerService().Compile(source);
		Assert.That(result.Diagnostics.Select(diagnostic => diagnostic.Code), Does.Contain("HP2002"));
	}
}
