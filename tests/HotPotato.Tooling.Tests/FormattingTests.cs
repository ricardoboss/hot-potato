using HotPotato.Syntax;
using HotPotato.Tooling.Formatting;
using NUnit.Framework;

namespace HotPotato.Tooling.Tests;

public sealed class FormattingTests
{
    [Test]
    public void NormalizesWhitespaceAndIndentation()
    {
        const string input = "i32 F( i32 a,i32 b){\nreturn a+b;\n}";
        const string expected = "i32 F(i32 a, i32 b) {\n    return a + b;\n}";
        var service = new HotPotatoParserService();
        Assert.That(SourceFormatter.Format(service.Parse(input)), Is.EqualTo(expected));
        Assert.That(SourceFormatter.Format(service.Parse(expected)), Is.EqualTo(expected));
    }

    [Test]
    public void PreservesTypedLiteralsGenericsAndComments()
    {
        const string input = "u8 F(){\n// keep  this\nreturn G<u8>(<u8> 1);\n}";
        const string expected = "u8 F() {\n    // keep  this\n    return G<u8>(<u8>1);\n}";
        Assert.That(SourceFormatter.Format(new HotPotatoParserService().Parse(input)), Is.EqualTo(expected));
    }

    [Test]
    public void RefusesInvalidSyntax() =>
        Assert.That(SourceFormatter.Format(new HotPotatoParserService().Parse("i32 F(){ return 1 }")), Is.Null);

    private static IEnumerable<string> Examples() =>
        Directory.EnumerateFiles(Path.Combine(TestContext.CurrentContext.TestDirectory, "Examples"), "*.hp", SearchOption.AllDirectories)
            .OrderBy(path => path, StringComparer.Ordinal);

    [TestCaseSource(nameof(Examples))]
    public void EveryExampleFormatsIdempotently(string path)
    {
        var service = new HotPotatoParserService();
        var formatted = SourceFormatter.Format(service.Parse(File.ReadAllText(path)));
        Assert.That(formatted, Is.Not.Null);
        var reparsed = service.Parse(formatted!);
        Assert.That(reparsed.Succeeded, Is.True);
        Assert.That(SourceFormatter.Format(reparsed), Is.EqualTo(formatted));
    }
}
