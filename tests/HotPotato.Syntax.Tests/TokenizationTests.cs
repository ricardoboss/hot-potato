using NUnit.Framework;

namespace HotPotato.Syntax.Tests;

public sealed class TokenizationTests
{
    [Test]
    public void TokenizationDoesNotReportParserErrors()
    {
        var service = new HotPotatoParserService();
        const string text = "public i32 A() { return 1 }";
        Assert.That(service.Tokenize(text).Succeeded, Is.True);
        Assert.That(service.Parse(text).Succeeded, Is.False);
    }

    [Test]
    public void BothStagesReportLexicalErrors()
    {
        var service = new HotPotatoParserService();
        const string text = "public i32 A() { return @1; }";
        Assert.That(service.Tokenize(text).Diagnostics.Single().Code, Is.EqualTo("HP1001"));
        Assert.That(service.Parse(text).Diagnostics.Any(d => d.Code == "HP1001"), Is.True);
    }
}
