using HotPotato.Syntax;
using NUnit.Framework;

namespace HotPotato.Compiler.Tests;

public sealed class CompletionTests
{
	[Test]
	public void CompletesTimerMembersFromInferredLocalInIncompleteCode()
	{
		var source =
			"import Core.Timers; public Result<void, TimerError> F() { var timer = try Timer.Create(); timer.| }";
		var names = Complete(source);
		Assert.That(names, Does.Contain("StartPeriodic").And.Contain("StartOnce").And.Contain("Tick"));
		Assert.That(names, Does.Not.Contain("Create"));
	}

	[Test]
	public void SuggestsTypedParametersLocalsAndVisibleSdkTypes()
	{
		var source = "import Core.Components; void F(u32 input) { var count = input; | }";
		var names = Complete(source);
		Assert.That(names, Does.Contain("count").And.Contain("input").And.Contain("ComponentDescription"));
	}

	[Test]
	public void DoesNotSuggestLocalsFromOtherScopesOrLaterStatements()
	{
		var source = "void F(u32 input) { if (true) { var hidden = input; } | var later = input; }";
		var names = Complete(source);
		Assert.That(names, Does.Contain("input").And.Not.Contain("hidden").And.Not.Contain("later"));
	}

	[Test]
	public void SuggestsProjectTypesWithRealVisibility()
	{
		const string path = "Main.hp";
		var source = new ProjectSource(new SourceText("import Core.Components; void F() { Ap }", path),
			"test",
			"Test",
			path,
			new HashSet<string>());
		var library = new ProjectSource(new SourceText(
				"internal class ApplicationState {} class ApplicationPrivate {}",
				"State.hp"),
			"test",
			"Test",
			"State.hp",
			new HashSet<string>());
		var offset = source.Source.Text.IndexOf("Ap ", StringComparison.Ordinal) + 2;
		var names = new CompilerService().Complete([source, library], path, offset).Select(symbol => symbol.Name);
		Assert.That(names, Does.Contain("ApplicationState").And.Not.Contain("ApplicationPrivate"));
	}

	[Test]
	public void RecoversAcrossIncompleteStatementsWithoutCrashing()
	{
		var names = Complete("void F(u32 input) { var broken = ; | }");
		Assert.That(names, Does.Contain("input"));
	}

	[Test]
	public void MissingSdkBaseClassHasExplicitImportFixAndCompletion()
	{
		const string path = "Application.hp";
		const string text = "class Application : StatelessComponent {}";
		ProjectSource source = new(new SourceText(text, path), "test", "Test", path, new HashSet<string>());
		var compiler = new CompilerService();
		var missing = compiler.Compile([source]).Diagnostics.Single(diagnostic =>
			diagnostic.Code == "HP2004" && diagnostic.Message.Contains("StatelessComponent"));
		var fixes = compiler.SuggestTypeImports([source], path, missing.Span);
		Assert.That(fixes.Select(fix => fix.ImportNamespace), Is.EqualTo(new[] { "Core.Components" }));

		var completions = compiler.Complete([source], path, text.IndexOf("StatelessComponent", StringComparison.Ordinal) + 5);
		Assert.That(completions.Single(symbol => symbol.Name == "StatelessComponent").ImportNamespace,
			Is.EqualTo("Core.Components"));

		var corrected = source with { Source = new("import Core.Components;\n" + text, path), };
		Assert.That(compiler.Compile([corrected]).Diagnostics, Is.Empty);
		var visible = compiler.Complete([corrected], path,
			corrected.Source.Text.IndexOf("StatelessComponent", StringComparison.Ordinal) + 5);
		Assert.That(visible.Single(symbol => symbol.Name == "StatelessComponent").ImportNamespace, Is.Null);
	}

	[Test]
	public void ImportCompletionOffersAccessibleNamespacesSeparately()
	{
		const string path = "Application.hp";
		const string text = "class Application : Shared {}";
		ProjectSource source = new(new SourceText(text, path), "app", "App", path, new HashSet<string> { "dep" });
		ProjectSource first = new(new SourceText("public abstract class Shared {} class SharedPrivate {}", "One.hp"),
			"dep", "One", "One.hp", new HashSet<string>());
		ProjectSource second = new(new SourceText("internal abstract class Shared {} public abstract class SharedPublic {}", "Two.hp"),
			"app", "Two", "Two.hp", new HashSet<string>());
		ProjectSource hidden = new(new SourceText("public abstract class SharedHidden {}", "Three.hp"),
			"other", "Three", "Three.hp", new HashSet<string>());
		var compiler = new CompilerService();
		var completions = compiler.Complete([source, first, second, hidden], path,
			text.IndexOf("Shared", StringComparison.Ordinal) + 4);
		Assert.That(completions.Where(symbol => symbol.Name == "Shared").Select(symbol => symbol.ImportNamespace),
			Is.EquivalentTo(new[] { "One", "Two" }));
		Assert.That(completions.Select(symbol => symbol.Name),
			Does.Contain("SharedPublic").And.Not.Contain("SharedPrivate").And.Not.Contain("SharedHidden"));
	}

	private static string[] Complete(string marked)
	{
		const string path = "Main.hp";
		var offset = marked.IndexOf('|');
		var text = marked.Remove(offset, 1);
		ProjectSource source = new(new SourceText(text, path), "test", "Test", path, new HashSet<string>());

		return [.. new CompilerService().Complete([source], path, offset).Select(symbol => symbol.Name)];
	}
}
