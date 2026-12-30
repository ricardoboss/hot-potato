using HotPotato.Compiler.Caching;
using HotPotato.Syntax;
using NUnit.Framework;

namespace HotPotato.Compiler.Tests;

public sealed class UnusedImportTests
{
	[Test]
	public void UnusedImportsAreOptInAndDoNotPreventBuilding()
	{
		const string source = "import Core.Timers; import Core.Components; class Application : StatelessComponent {}";
		var compiler = new CompilerService();
		Assert.That(compiler.Compile(source).Diagnostics, Is.Empty);

		var result = compiler.Compile(source, "Main.hp", reportUnusedImports: true);
		Assert.That(result.Succeeded, Is.True, string.Join("\n", result.Diagnostics));
		var hint = result.Diagnostics.Single();
		Assert.That(hint.Code, Is.EqualTo("HP2015"));
		Assert.That(hint.IsWarning, Is.True);
		Assert.That(hint.Span.Path, Is.EqualTo("Main.hp"));
		Assert.That(source.Substring(hint.Span.Start, hint.Span.Length), Is.EqualTo("import Core.Timers;"));
	}

	[Test]
	public void FullyQualifiedNamesDoNotUseImports()
	{
		var result = new CompilerService().Compile(
			"import Core.Components; class Application : Core.Components.StatelessComponent {}",
			reportUnusedImports: true);
		Assert.That(result.Succeeded, Is.True, string.Join("\n", result.Diagnostics));
		Assert.That(result.Diagnostics.Single().Message, Does.Contain("Core.Components"));
	}

	[Test]
	public void SemanticFunctionLookupsArePerFileAndRemainCorrectWithWarmCache()
	{
		var sources = new[]
		{
			Project("A.hp", "App", "import Library; import Core.Components; public i32 A() { return Read(); }"),
			Project("B.hp", "App", "import Library; import Core.Components; class Application : StatelessComponent {}"),
			Project("Read.hp", "Library", "public i32 Read() { return 42; }"),
		};
		var compiler = new CompilerService();
		var cache = new CompilationCache();
		Assert.That(compiler.Compile(sources, cache: cache).Succeeded, Is.True);
		Assert.That(compiler.Compile(sources, cache: cache).Succeeded, Is.True);

		for (var i = 0; i < 2; i++)
		{
			var result = compiler.Compile(sources, cache: cache, reportUnusedImports: true);
			Assert.That(result.Succeeded, Is.True, string.Join("\n", result.Diagnostics));
			Assert.That(result.Diagnostics.Select(hint => (hint.Span.Path, hint.Message)),
				Is.EquivalentTo(new[]
				{
					("A.hp", "Unused import 'Core.Components'."),
					("B.hp", "Unused import 'Library'."),
				}));
		}
	}

	[Test]
	public void LocalSymbolsShadowImportedSymbols()
	{
		var result = new CompilerService().Compile([
				Project("A.hp", "App", "import Library; i32 Read() { return 1; } public i32 A() { return Read(); }"),
				Project("Read.hp", "Library", "public i32 Read() { return 42; }"),
			],
			reportUnusedImports: true);

		Assert.That(result.Succeeded, Is.True, string.Join("\n", result.Diagnostics));
		Assert.That(result.Diagnostics.Single().Message, Does.Contain("Library"));
	}

	[Test]
	public void UninstantiatedGenericDeclarationsKeepImportedTypes()
	{
		var result = new CompilerService().Compile([
				Project("A.hp", "App", "import Library; public struct Wrapper<T> { public Imported Field; }"),
				Project("Imported.hp", "Library", "public struct Imported { public i32 Value; }"),
			],
			reportUnusedImports: true);

		Assert.That(result.Succeeded, Is.True, string.Join("\n", result.Diagnostics));
		Assert.That(result.Diagnostics, Is.Empty);
	}

	[Test]
	public void DocumentationReferencesKeepImports()
	{
		var result = new CompilerService().Compile([
				Project("A.hp", "App", "import Library;\n/// See [Read].\npublic i32 A() { return 1; }"),
				Project("Read.hp", "Library", "public i32 Read() { return 42; }"),
			],
			reportUnusedImports: true);

		Assert.That(result.Succeeded, Is.True, string.Join("\n", result.Diagnostics));
		Assert.That(result.Diagnostics, Is.Empty);
	}

	[TestCase("import Core.Components; class Application :")]
	[TestCase("import Core.Components; import Missing; class Application : StatelessComponent {}")]
	public void IncompleteOrInvalidSourceDoesNotReportUnusedImports(string source)
	{
		var result = new CompilerService().Compile(source, reportUnusedImports: true);
		Assert.That(result.Succeeded, Is.False);
		Assert.That(result.Diagnostics.Select(diagnostic => diagnostic.Code), Does.Not.Contain("HP2015"));
	}

	private static ProjectSource Project(string path, string @namespace, string text) =>
		new(new SourceText(text, path), "app", @namespace, path, new HashSet<string>());
}
