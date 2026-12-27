using NUnit.Framework;

namespace HotPotato.Syntax.Tests;

public sealed class LiteralEscapeTests
{
    [TestCase(@"char F() { return '\n'; }")]
    [TestCase(@"char F() { return '\0'; }")]
    [TestCase(@"char F() { return '\e'; }")]
    [TestCase(@"char F() { return '\u0041'; }")]
    [TestCase(@"char F() { return '\U0001F600'; }")]
    [TestCase(@"char F() { return '\\'; }")]
    [TestCase(@"char F() { return '\''; }")]
    [TestCase("string F() { return \"\\\"quoted\\\"\\n\\u0041\\U0001F600\"; }")]
    public void AcceptsValidEscape(string source) =>
        Assert.That(new HotPotatoParserService().Parse(source).Diagnostics, Is.Empty);

    [TestCase(@"char F() { return '\q'; }")]
    [TestCase(@"char F() { return '\x41'; }")]
    [TestCase(@"char F() { return '\u12'; }")]
    [TestCase(@"char F() { return '\uD800'; }")]
    [TestCase(@"char F() { return '\U00110000'; }")]
    [TestCase("string F() { return \"\\q\"; }")]
    public void RejectsInvalidEscape(string source) =>
        Assert.That(new HotPotatoParserService().Tokenize(source).Diagnostics.Single().Code, Is.EqualTo("HP1004"));

    [TestCase(@"char F() { return '\nA'; }")]
    [TestCase(@"char F() { return '\u0041\u0042'; }")]
    public void RejectsMultipleDecodedScalars(string source) =>
        Assert.That(new HotPotatoParserService().Parse(source).Diagnostics.Single().Code, Is.EqualTo("HP1003"));
}
