using System.Net;
using System.Text.RegularExpressions;
using HotPotato.Tooling;
using NUnit.Framework;

namespace HotPotato.Tooling.Tests;

public sealed class HtmlSyntaxHighlighterTests
{
	[TestCase("public u32 Answer() { return 42; }")]
	[TestCase("// <script>alert('unsafe')</script>\n\tvar value = \"<&>\";\n")]
	[TestCase("public i32 Broken() {\n\treturn @\n")]
	public void PreservesAndEscapesSource(string source)
	{
		var markup = HtmlSyntaxHighlighter.Render(source);
		var text = WebUtility.HtmlDecode(Regex.Replace(markup, "</?span[^>]*>", ""));

		Assert.That(text, Is.EqualTo(source));
		Assert.That(markup, Does.Not.Contain("<script>"));
	}

	[Test]
	public void HighlightsKnownTokens()
	{
		var markup = HtmlSyntaxHighlighter.Render("public u32 Answer() { return 42; }");

		Assert.That(markup, Does.Contain("<span class=\"token-keyword\">public</span>"));
		Assert.That(markup, Does.Contain("<span class=\"token-number\">42</span>"));
	}
}
