using NUnit.Framework;

namespace HotPotato.Cli.Tests;

public sealed class FormatTests
{
    [Test]
    public async Task FormatsOnlyWithExplicitWrite()
    {
        var path = Path.GetTempFileName();
        try
        {
            const string input = "i32 F(){\nreturn 1;\n}";
            await File.WriteAllTextAsync(path, input);
            var preview = await CliProcess.Run("format", path);
            Assert.That(preview.ExitCode, Is.Zero, preview.Error);
            Assert.That(preview.Output, Does.Contain("    return 1;"));
            Assert.That(await File.ReadAllTextAsync(path), Is.EqualTo(input));

            var check = await CliProcess.Run("format", path, "--check");
            Assert.That(check.ExitCode, Is.EqualTo(1));
            var write = await CliProcess.Run("format", path, "--write");
            Assert.That(write.ExitCode, Is.Zero, write.Error);
            Assert.That(await File.ReadAllTextAsync(path), Is.EqualTo("i32 F() {\n    return 1;\n}"));
            Assert.That((await CliProcess.Run("format", path, "--check")).ExitCode, Is.Zero);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
