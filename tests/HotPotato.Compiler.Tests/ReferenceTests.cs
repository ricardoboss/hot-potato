using NUnit.Framework;

namespace HotPotato.Compiler.Tests;

public sealed class ReferenceTests
{
	[Test]
	public void RenamesCrossFileFunctionWithoutTouchingOtherSymbolsOrComments()
	{
		const string first = "public i32 Compute() { return 1; }";
		const string second = "public i32 Use() { return Compute(); } // Compute";
		const string third = "public i32 Compute() { return 2; } public i32 Other() { return Compute(); }";
		ProjectSource[] sources = [Source("A.hp", first), Source("B.hp", second), Source("C.hp", third, "Other")];
		var compiler = new CompilerService();
		var refs = compiler.FindReferences(sources, "B.hp", second.IndexOf("Compute", StringComparison.Ordinal));
		Assert.That(refs.Select(reference => reference.Span.Path), Is.EquivalentTo(new[] { "A.hp", "B.hp", }));
		Assert.That(refs.Count(reference => reference.IsDeclaration), Is.EqualTo(1));
		Assert.That(compiler.FindReferences(sources, "B.hp", second.IndexOf("Compute", StringComparison.Ordinal),
			false).Count, Is.EqualTo(1));
		Assert.That(compiler.RenameReferences(sources, "A.hp", first.IndexOf("Compute", StringComparison.Ordinal),
			"Calculate").Select(reference => reference.Span), Is.EquivalentTo(refs.Select(reference => reference.Span)));
	}

	[Test]
	public void RenamesLocalAndNamedParameterReferences()
	{
		const string text = "public i32 F({i32 value}) { var result = value; return result + value; } " +
		                    "public i32 G() { return F(value: 2); }";
		ProjectSource[] sources = [Source("Main.hp", text)];
		var compiler = new CompilerService();
		Assert.That(compiler.RenameReferences(sources, "Main.hp", text.IndexOf("value", StringComparison.Ordinal),
			"number").Count, Is.EqualTo(4));
		Assert.That(compiler.RenameReferences(sources, "Main.hp", text.IndexOf("result", StringComparison.Ordinal),
			"sum").Count, Is.EqualTo(2));
	}

	[Test]
	public void RejectsRenamingIntoExistingFunction()
	{
		const string text = "public i32 First() { return 1; } public i32 Second() { return First(); }";
		ProjectSource[] sources = [Source("Main.hp", text)];
		Assert.Throws<InvalidOperationException>(() => new CompilerService().RenameReferences(sources, "Main.hp",
			text.IndexOf("First", StringComparison.Ordinal), "Second"));
	}

	[Test]
	public void ResolvesProjectTypeAndSdkReferences()
	{
		const string text = "import Core.Components; class App : StatelessComponent {} " +
		                    "public ComponentDescription Start() { return new App(); }";
		ProjectSource[] sources = [Source("Main.hp", text)];
		var compiler = new CompilerService();
		Assert.That(compiler.RenameReferences(sources, "Main.hp", text.IndexOf("App", StringComparison.Ordinal),
			"Application").Count, Is.EqualTo(2));
		Assert.That(compiler.RenameReferences(sources, "Main.hp",
			text.IndexOf("StatelessComponent", StringComparison.Ordinal), "Changed"), Is.Empty);
	}

	[Test]
	public void RenamesStructMemberAtInitializationAndRead()
	{
		const string text = "public struct Point { public i32 X; } " +
		                    "public i32 Read() { var point = new Point() { X = 1 }; return point.X; }";
		ProjectSource[] sources = [Source("Main.hp", text)];
		var compiler = new CompilerService();
		Assert.That(compiler.RenameReferences(sources, "Main.hp", text.IndexOf("X", StringComparison.Ordinal),
			"Y").Count, Is.EqualTo(3));
	}

	[Test]
	public void RenamesEnumCaseAndPatternWithoutTouchingOtherEnum()
	{
		const string text = "enum Choice { First, Second } enum Other { First } " +
		                    "i32 F(Choice choice) { return match choice { First => 1, Second => 2 }; } " +
		                    "Choice G() { return Choice.First; }";
		ProjectSource[] sources = [Source("Main.hp", text)];
		var compiler = new CompilerService();
		Assert.That(compiler.RenameReferences(sources, "Main.hp", text.IndexOf("First", StringComparison.Ordinal),
			"Another").Count, Is.EqualTo(3));
	}

	[Test]
	public void FindsComponentMethodGroupAndCall()
	{
		const string text = """
			import Core.Components;
			import Core.Timers;
			class Counter : StatefulComponent<State> {}
			class State : ComponentState<Counter, TimerError> {
				public override Result<void, TimerError> Initialize() {
					var timer = try Timer.Create();
					try timer.Tick.Subscribe(Tick);
					return Ok();
				}
				[NonBlocking] void Tick(TimerTick tick) { Add(); }
				void Add() {}
			}
			""";
		ProjectSource[] sources = [Source("Main.hp", text)];
		var compiler = new CompilerService();
		Assert.That(compiler.RenameReferences(sources, "Main.hp", text.IndexOf("Subscribe(Tick", StringComparison.Ordinal) + 10,
			"OnTick").Count, Is.EqualTo(2));
		Assert.That(compiler.RenameReferences(sources, "Main.hp", text.IndexOf("Add", StringComparison.Ordinal),
			"Increment").Count, Is.EqualTo(2));
	}

	[Test]
	public void RenamesTypedErrorPayloadBinding()
	{
		const string text = """
			Result<u32, u32> Read() { return Error(7); }
			u32 Answer() {
				return do { yield try Read(); } match {
					Ok(value) => value,
					Error(u32 error) => { yield error; },
				};
			}
			""";
		ProjectSource[] sources = [Source("Main.hp", text)];
		var offset = text.IndexOf("error", StringComparison.Ordinal);
		Assert.That(new CompilerService().RenameReferences(sources, "Main.hp", offset, "failure").Count,
			Is.EqualTo(2));
	}

	private static ProjectSource Source(string path, string text, string ns = "Test") =>
		new(new(text, path), "test", ns, path, new HashSet<string>());
}
