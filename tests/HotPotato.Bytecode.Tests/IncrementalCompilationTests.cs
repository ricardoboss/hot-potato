using HotPotato.Compiler;
using HotPotato.Compiler.Caching;
using NUnit.Framework;

namespace HotPotato.Bytecode.Tests;

public sealed class IncrementalCompilationTests
{
	[Test]
	public void ReusesUnchangedFilesAndRelinksBodyEditsDeterministically()
	{
		var directory = Directory.CreateTempSubdirectory("hp-ir-cache-");
		try
		{
			var value = Source("Value.hp", "public i32 Value() { return 1; }");
			var caller = Source("Caller.hp", "public i32 Caller() { return Value(); }");
			var constant = Source("Constant.hp", "const i32 Derived = Value();");
			var cold = new CompilationCache(directory.FullName);
			var original = Emit([value, caller, constant], cold);
			Assert.That(cold.LoweredFiles, Is.EqualTo(2));
			Assert.That(cold.ReusedFiles, Is.Zero);

			var warm = new CompilationCache(directory.FullName);
			AssertSameImage(original, Emit([value, caller, constant], warm));
			Assert.That(warm.ReusedFiles, Is.EqualTo(2));
			Assert.That(warm.LoweredFiles, Is.Zero);

			value = Source("Value.hp", "public i32 Value() { return 2; }");
			var edited = new CompilationCache(directory.FullName);
			var changed = Emit([value, caller, constant], edited);
			Assert.That(edited.ReusedFiles, Is.EqualTo(1));
			Assert.That(edited.LoweredFiles, Is.EqualTo(1));
			Assert.That(changed.Bytes, Is.Not.EqualTo(original.Bytes));
			AssertSameImage(Emit([value, caller, constant]), changed);

			var artifactCount = Directory.GetFiles(directory.FullName, "*.hpic").Length;
			Assert.That(artifactCount, Is.EqualTo(2));
			foreach (var artifact in Directory.GetFiles(directory.FullName, "*.hpic"))
				File.WriteAllBytes(artifact, [1, 2, 3]);

			var corrupt = new CompilationCache(directory.FullName);
			AssertSameImage(changed, Emit([value, caller, constant], corrupt));
			Assert.That(corrupt.ReusedFiles, Is.Zero);
			Assert.That(corrupt.LoweredFiles, Is.EqualTo(2));

			var recovered = new CompilationCache(directory.FullName);
			AssertSameImage(changed, Emit([value, caller, constant], recovered));
			Assert.That(recovered.ReusedFiles, Is.EqualTo(2));
		}
		finally
		{
			directory.Delete(true);
		}
	}

	[Test]
	public void InvalidatesVisibleDeclarationsButNotIndependentPackages()
	{
		var directory = Directory.CreateTempSubdirectory("hp-ir-cache-");
		try
		{
			var baseType = Source("Base.hp", "public struct Box<T> { public T Value; }", "base", "Base");
			var library = Source("Library.hp",
				"import Base; public Box<i32> Create() { return new Box<i32> { Value = 1 }; }",
				"library",
				"Library",
				["base"]);
			var app = Source("Main.hp",
				"import Library; public i32 Run() { var box = Create(); return box.Value; }",
				"app",
				"App",
				["library"]);
			var unrelated = Source("Other.hp", "public i32 Other() { return 8; }", "other", "Other");
			var initial = new CompilationCache(directory.FullName);
			_ = Emit([baseType, library, app, unrelated], initial);
			Assert.That(initial.LoweredFiles, Is.EqualTo(3));

			baseType = Source("Base.hp", "public struct Box<T> { public T Value; public u8 Tag; }", "base", "Base");
			var edited = new CompilationCache(directory.FullName);
			var image = Emit([baseType, library, app, unrelated], edited);
			Assert.That(edited.ReusedFiles, Is.EqualTo(1));
			Assert.That(edited.LoweredFiles, Is.EqualTo(2));
			AssertSameImage(Emit([baseType, library, app, unrelated]), image);
		}
		finally
		{
			directory.Delete(true);
		}
	}

	[Test]
	public void NewVisibleDeclarationCannotHideAmbiguousLookup()
	{
		var directory = Directory.CreateTempSubdirectory("hp-ir-cache-");
		try
		{
			var one = Source("One.hp", "public i32 Value() { return 1; }", "one", "One");
			var two = Source("Two.hp", "public i32 Other() { return 2; }", "two", "Two");
			var app = Source("Main.hp", "import One; import Two; public i32 Run() { return Value(); }",
				"app", "App", ["one", "two"]);
			_ = Emit([one, two, app], new(directory.FullName));

			two = Source("Two.hp",
				"public i32 Other() { return 2; } public i32 Value() { return 3; }",
				"two",
				"Two");
			var cache = new CompilationCache(directory.FullName);
			var result = new CompilerService().Compile([one, two, app], cache: cache);
			Assert.That(result.Succeeded, Is.False);
			Assert.That(result.Diagnostics.Any(diagnostic =>
				diagnostic.Code == "HP2004" && diagnostic.Message.Contains("Ambiguous function")), Is.True);
			Assert.That(cache.ReusedFiles, Is.EqualTo(1));
			Assert.That(cache.LoweredFiles, Is.EqualTo(2));
		}
		finally
		{
			directory.Delete(true);
		}
	}

	[Test]
	public void ComponentImageAndSourceMapMatchAfterCacheRoundTrip()
	{
		var directory = Directory.CreateTempSubdirectory("hp-ir-cache-");
		try
		{
			var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "EventMonitor");
			ProjectSource[] sources =
			[
				.. Directory.GetFiles(path, "*.hp").Order(StringComparer.Ordinal).Select(file =>
					Source(Path.GetFileName(file), File.ReadAllText(file), "event-monitor", "EventMonitor")),
			];
			var cold = new CompilationCache(directory.FullName);
			var original = Emit(sources, cold);
			Assert.That(cold.LoweredFiles, Is.EqualTo(3));
			var warm = new CompilationCache(directory.FullName);
			AssertSameImage(original, Emit(sources, warm));
			Assert.That(warm.ReusedFiles, Is.EqualTo(3));
			Assert.That(warm.LoweredFiles, Is.Zero);
			AssertSameImage(Emit(sources), original);

			var release = Emit(sources, warm, debug: false);
			Assert.That(release.Bytes, Is.Not.EqualTo(original.Bytes));
			AssertSameImage(Emit(sources, debug: false), release);
		}
		finally
		{
			directory.Delete(true);
		}
	}

	[Test]
	public void ReusesParsedSyntaxAndIrWhenWatchingOneEditedFile()
	{
		var directory = Directory.CreateTempSubdirectory("hp-watch-cache-");
		try
		{
			var value = Source("Value.hp", "public i32 Value() { return 1; }");
			var caller = Source("Caller.hp", "public i32 Caller() { return Value(); }");
			var cache = new CompilationCache(directory.FullName);
			_ = Emit([value, caller], cache);
			Assert.That(cache.ParsedFiles, Is.EqualTo(2));

			value = Source("Value.hp", "public i32 Value() { return 3; }");
			var changed = Emit([value, caller], cache);
			Assert.That(cache.ParsedFiles, Is.EqualTo(3));
			Assert.That(cache.LoweredFiles, Is.EqualTo(3));
			Assert.That(cache.ReusedFiles, Is.EqualTo(1));
			AssertSameImage(Emit([value, caller]), changed);
		}
		finally
		{
			directory.Delete(true);
		}
	}

	[Test]
	public void RebuildsGenericDemandsWithoutDiscardingUnrelatedCachedFunctions()
	{
		var template = Source("Generic.hp", "public T Identity<T>(T value) where T: copyable { return value; }");
		var caller = Source("Caller.hp", "public u8 Caller() { return Identity(<u8>42); }");
		var unrelated = Source("Other.hp", "public i32 Other() { return 7; }");
		var cache = new CompilationCache();
		var initial = Emit([template, caller, unrelated], cache);
		Assert.That(cache.LoweredFiles, Is.EqualTo(2));

		AssertSameImage(initial, Emit([template, caller, unrelated], cache));
		Assert.That(cache.ReusedFiles, Is.EqualTo(1));
		Assert.That(cache.LoweredFiles, Is.EqualTo(3));

		caller = Source("Caller.hp", "public u16 Caller() { return Identity(<u16>42); }");
		var changed = Emit([template, caller, unrelated], cache);
		Assert.That(cache.LoweredFiles, Is.EqualTo(5));
		Assert.That(changed.Bytes, Is.Not.EqualTo(initial.Bytes));
		AssertSameImage(Emit([template, caller, unrelated]), changed);
	}

	private static ProjectSource Source(string path,
		string text,
		string package = "app",
		string ns = "App",
		string[]? dependencies = null) =>
		new(new(text, package + "/" + path), package, ns, path, new HashSet<string>(dependencies ?? []));

	private static BytecodeImage Emit(ProjectSource[] sources, CompilationCache? cache = null, bool debug = true)
	{
		var result = new CompilerService().Compile(sources, cache: cache);
		Assert.That(result.Succeeded, Is.True, string.Join(Environment.NewLine, result.Diagnostics));

		return BytecodeEmitter.Emit(result.Program!, debug);
	}

	private static void AssertSameImage(BytecodeImage expected, BytecodeImage actual)
	{
		Assert.That(actual.Bytes, Is.EqualTo(expected.Bytes));
		Assert.That(actual.SourceMap, Is.EqualTo(expected.SourceMap));
	}
}
