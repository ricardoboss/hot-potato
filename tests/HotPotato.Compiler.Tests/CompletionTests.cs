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

	private static string[] Complete(string marked)
	{
		const string path = "Main.hp";
		var offset = marked.IndexOf('|');
		var text = marked.Remove(offset, 1);
		ProjectSource source = new(new SourceText(text, path), "test", "Test", path, new HashSet<string>());

		return [.. new CompilerService().Complete([source], path, offset).Select(symbol => symbol.Name)];
	}
}
