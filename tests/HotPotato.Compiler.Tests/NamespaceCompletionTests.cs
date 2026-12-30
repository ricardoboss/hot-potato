using HotPotato.Syntax;
using NUnit.Framework;

namespace HotPotato.Compiler.Tests;

public sealed class NamespaceCompletionTests
{
	[TestCase("import |", "Core", "Core")]
	[TestCase("import Co|", "Core", "Core")]
	[TestCase("import Core.|", "Timers", "Core.Timers")]
	[TestCase("import Core.Ti|", "Timers", "Core.Timers")]
	[TestCase("import Core.Bits;\nimport Core. |", "Components", "Core.Components")]
	[TestCase("import Core.Bits\nimport Core.Co|", "Components", "Core.Components")]
	[TestCase("import Core.C|omponents;", "Components", "Core.Components")]
	[TestCase("import /* comment */ Core.Co|", "Components", "Core.Components")]
	public void CompletesNamespaceSegments(string marked, string segment, string qualified)
	{
		var completions = Complete(marked);
		Assert.That(completions, Is.Not.Empty);
		Assert.That(completions.All(item => item.Kind == CompletionKind.Namespace), Is.True);
		Assert.That(completions.Single(item => item.Name == segment).Detail, Is.EqualTo(qualified));
		Assert.That(completions.All(item => item.ImportNamespace is null), Is.True);
	}

	[Test]
	public void OffersOnlyAccessibleProjectAndTargetNamespaces()
	{
		var core = Complete("import |");
		Assert.That(core.Select(item => item.Name),
			Does.Contain("App").And.Contain("Core").And.Contain("Library").And.Not.Contain("Hidden")
				.And.Not.Contain("Device"));

		var device = Complete("import Device.|", "lilygo-t5-v2-4-q299-a");
		Assert.That(device.Select(item => item.Name), Does.Contain("Display").And.Contain("Http"));
		Assert.That(Complete("import Library.|").Select(item => item.Name), Is.EqualTo(new[] { "Sensors" }));
		Assert.That(Complete("import Hidden.|"), Is.Empty);
		Assert.That(Complete("import Device.|"), Is.Empty);
	}

	[Test]
	public void DoesNotOfferNamespaceCompletionsOutsideAnImport()
	{
		var completions = Complete("import Core.Timers; public void F() { | }");
		Assert.That(completions, Is.Not.Empty);
		Assert.That(completions.All(item => item.Kind != CompletionKind.Namespace), Is.True);
		Assert.That(Complete("import Core. // |").All(item => item.Kind != CompletionKind.Namespace), Is.True);
		Assert.That(Complete("import Core; |").All(item => item.Kind != CompletionKind.Namespace), Is.True);
	}

	private static IReadOnlyList<CompletionSymbol> Complete(string marked, string? target = null)
	{
		const string path = "Main.hp";
		var offset = marked.IndexOf('|');
		var text = marked.Remove(offset, 1);
		ProjectSource project = new(new SourceText(text, path), "app", "App", path, new HashSet<string> { "dep" });
		ProjectSource library = new(new SourceText("public abstract class Sensor {}", "Sensor.hp"),
			"dep", "Library.Sensors", "Sensor.hp", new HashSet<string>());
		ProjectSource hidden = new(new SourceText("public abstract class Sensor {}", "Hidden.hp"),
			"transitive", "Hidden", "Hidden.hp", new HashSet<string>());

		return new CompilerService(target).Complete([project, library, hidden], path, offset);
	}
}
