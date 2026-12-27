using NUnit.Framework;

namespace HotPotato.Cli.Tests;

public sealed class InspectionTests
{
    private static string Example => Path.Combine(TestContext.CurrentContext.TestDirectory, "Examples", "basics", "Fibonacci.hp");

    [TestCase("tokens", "Identifier")]
    [TestCase("parse", "compilationUnit")]
    [TestCase("ast", "function: Fibonacci")]
    [TestCase("highlight", "public u64 Fibonacci")]
    public async Task InspectsExample(string command, string expected)
    {
        var result = await CliProcess.Run(command, Example);
        Assert.That(result.ExitCode, Is.Zero, result.Error);
        Assert.That(result.Output, Does.Contain(expected));
        Assert.That(result.Error, Is.Empty);
    }

    [TestCase("mermaid", "flowchart LR")]
    [TestCase("mermaid-url", "https://mermaid.live/edit#pako:")]
    public async Task ExportsAst(string format, string prefix)
    {
        var result = await CliProcess.Run("ast", Example, "--format", format);
        Assert.That(result.ExitCode, Is.Zero, result.Error);
        Assert.That(result.Output, Does.StartWith(prefix));
        Assert.That(result.Error, Is.Empty);
    }

    [Test]
    public async Task ReportsParseDiagnosticsButStillAllowsTokenInspection()
    {
        var path = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(path, "i32 F() { return 1 }");
            var parsed = await CliProcess.Run("parse", path);
            Assert.That(parsed.ExitCode, Is.EqualTo(1));
            Assert.That(parsed.Error, Does.Contain("HP1002"));
            Assert.That(parsed.Error, Does.Contain("missing ';'"));
            Assert.That(parsed.Error, Does.Contain("^"));
            var tokens = await CliProcess.Run("tokens", path);
            Assert.That(tokens.ExitCode, Is.Zero, tokens.Error);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
