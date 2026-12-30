using HotPotato.Syntax;
using NUnit.Framework;

namespace HotPotato.Compiler.Tests;

public sealed class NavigationTests
{
	[Test]
	public void FindsTheActualCrossFileTypeAndEmbeddedSdkDefinition()
	{
		const string main = "import Core.Components; [EntryPoint, NonBlocking] public ComponentDescription Start() { return new Application(); }";
		const string app = "import Core.Components; internal class Application : StatelessComponent {}";
		ProjectSource[] sources = [Source("Main.hp", main), Source("Application.hp", app)];
		var compiler = new CompilerService();
		var application = compiler.InspectSymbol(sources, "Main.hp", main.IndexOf("Application", StringComparison.Ordinal) + 1)
			.Single().Definition!;
		Assert.That(application.Source.Path, Is.EqualTo("Application.hp"));
		Assert.That(application.IsSdk, Is.False);
		var sdk = compiler.InspectSymbol(sources, "Application.hp", app.IndexOf("StatelessComponent", StringComparison.Ordinal) + 1)
			.Single().Definition!;
		Assert.That(sdk.IsSdk, Is.True);
		Assert.That(sdk.Source.Path, Is.EqualTo("sdk/Core.Components.hp"));
		Assert.That(DeclarationText.Stub(sdk.Source, sdk.Declaration),
			Does.Contain("abstract class StatelessComponent").And.Contain("DescribeChildren();").And.Not.Contain("return []"));
	}

	[Test]
	public void ResolvesNamedArgumentAndItsDocumentationAtTheCursor()
	{
		const string text = """
			/// Adds two numbers.
			///
			/// The [left] is the first value.
			///
			/// The [right] is optional.
			public i32 Add(i32 left, {i32 right = 0}) { return left + right; }
			public i32 Answer() { return Add(1, right: 2); }
			""";
		var sources = new[] { Source("Main.hp", text), };
		var signature = new CompilerService().SignatureHelp(sources, "Main.hp",
			text.IndexOf("right: 2", StringComparison.Ordinal) + 7).Single();
		Assert.That(signature.Parameters.Select(parameter => parameter.Name), Is.EqualTo(new[] { "left", "right", }));
		Assert.That(signature.ActiveParameter, Is.EqualTo(1));
		Assert.That(signature.Definition!.Markdown, Does.Contain("The [right] is optional."));
	}

	[Test]
	public void ResolvesNativeMemberWithoutExposingImplicitReceiverParameter()
	{
		const string text = """
			import Core.Timers;
			public Result<void, TimerError> F() {
			    var timer = try Timer.Create();
			    return timer.StartOnce(100);
			}
			""";
		var sources = new[] { Source("Main.hp", text), };
		var signature = new CompilerService().SignatureHelp(sources, "Main.hp",
			text.IndexOf("100", StringComparison.Ordinal) + 2).Single();
		Assert.That(signature.Parameters.Select(parameter => parameter.Name), Is.EqualTo(new[] { "delay" }));
		Assert.That(signature.ActiveParameter, Is.Zero);
	}

	private static ProjectSource Source(string path, string text) =>
		new(new SourceText(text, path), "test", "Test", path, new HashSet<string>());
}
