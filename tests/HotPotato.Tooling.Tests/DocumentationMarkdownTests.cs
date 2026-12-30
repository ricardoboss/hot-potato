using NUnit.Framework;

namespace HotPotato.Tooling.Tests;

public sealed class DocumentationMarkdownTests
{
	[Test]
	public void DerivesParameterDocumentationFromWholeMarkdownParagraphs()
	{
		var markdown = new DocumentationMarkdown("""
			Arms a timer.

			The [delay] is in milliseconds. Use [timer] only while disarmed.

			The [delay] must be positive.

			The [error] describes a failure; [delay](https://example.com) is a normal link.

			```hp
			[delay]
			```

			Inline `[delay]` is code.
			""");
		string Format(string name) => $"`{name}`";
		Assert.That(markdown.References, Is.EquivalentTo(new[] { "delay", "timer", "error", }));
		Assert.That(markdown.ForParameter("delay", Format),
			Is.EqualTo("The `delay` is in milliseconds. Use `timer` only while disarmed.\n\nThe `delay` must be positive."));
		Assert.That(markdown.ForParameter("timer", Format),
			Is.EqualTo("The `delay` is in milliseconds. Use `timer` only while disarmed."));
		Assert.That(markdown.ForParameter("missing", Format), Is.Empty);
		Assert.That(markdown.Render(Format), Does.Contain("[delay](https://example.com)").And.Contain("`[delay]`"));
	}
}
