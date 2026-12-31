using NUnit.Framework;

namespace HotPotato.Cli.Tests;

public sealed class IrTests
{
	[Test]
	public async Task CompilesFibonacciAndPrintsTypedControlFlow()
	{
		var file = Path.Combine(TestContext.CurrentContext.TestDirectory, "Examples", "basics", "Fibonacci.hp");
		var result = await CliProcess.Run("dev", "ir", file);
		Assert.That(result.ExitCode, Is.Zero, result.Error);
		Assert.That(result.Output, Does.Contain("const TenthFibonacci: u64 = 55"));
		Assert.That(result.Output, Does.Contain("function Fibonacci(%0(index): u32) -> u64"));
		Assert.That(result.Output, Does.Contain("branch"));
		Assert.That(result.Output, Does.Contain("jump bb"));
	}

	[TestCase("char F() { return 'x'; }", "╰──╯")]
	[TestCase("class Widget {\n    public i32 X() {\n        return 2;\n    }\n}", "╰ 5 │")]
	public async Task RendersBracketedDiagnosticSpans(string source, string range)
	{
		var path = Path.GetTempFileName();

		try
		{
			await File.WriteAllTextAsync(path, source);
			var result = await CliProcess.RunWithGitHubActions("dev", "ir", path);
			Assert.That(result.ExitCode, Is.EqualTo(1));
			Assert.That(result.Error, Does.Contain("╭─ HP2001"));
			Assert.That(result.Error, Does.Contain(range));
			Assert.That(result.Error, Does.Contain("├"));
			Assert.That(result.Error, Does.Contain(Path.GetFileName(path) + " ─╯"));
			var lines = result.Error.Split('\n', StringSplitOptions.RemoveEmptyEntries)
				.Select(line => line.TrimEnd('\r'))
				.ToArray();
			Assert.That(lines.Select(line => line.Length).Distinct().Count(), Is.EqualTo(1));

			if (source.Contains('\n'))
			{
				Assert.That(result.Error, Does.Contain("╭ 1 │"));
				Assert.That(result.Error, Does.Contain("│ 2 │"));
				Assert.That(result.Error, Does.Contain("╰ 5 │"));
				Assert.That(result.Error, Does.Not.Contain("│   │"));
			}
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Test]
	public async Task KeepsWrappedErrorRangeAligned()
	{
		var path = Path.GetTempFileName();

		try
		{
			var identifier = new string('a', 100);
			await File.WriteAllTextAsync(path, $"i32 F() {{ return {identifier}; }}");
			var result = await CliProcess.RunWithGitHubActions("dev", "ir", path);
			Assert.That(result.ExitCode, Is.EqualTo(1));
			Assert.That(result.Error, Does.Contain("╰────"));
			Assert.That(result.Error, Does.Contain("────╯"));
			var lines = result.Error.Split('\n', StringSplitOptions.RemoveEmptyEntries)
				.Select(line => line.TrimEnd('\r'))
				.ToArray();
			Assert.That(lines.Select(line => line.Length).Distinct().Count(), Is.EqualTo(1));
		}
		finally
		{
			File.Delete(path);
		}
	}
}
