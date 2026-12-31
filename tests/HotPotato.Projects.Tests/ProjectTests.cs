using System.Diagnostics;
using HotPotato.Compiler;
using HotPotato.Compiler.Types;
using HotPotato.Compiler.Ir;
using NUnit.Framework;

namespace HotPotato.Projects.Tests;

public sealed class ProjectTests
{
	[Test]
	public async Task CompilesLocalDependenciesAndWatchesLibraryChanges()
	{
		var fixture = Directory.CreateTempSubdirectory("hp-project-");

		try
		{
			var app = Create(fixture.FullName,
				"app",
				"App",
				"application",
				"[dependencies]\nlib = { path = \"../lib\" }");
			var lib = Create(fixture.FullName, "lib", "Lib", "library");
			Write(app, "main.hp", "import Lib.Math; public i32 Answer() { return Twice(Value()); }");
			Write(app, "value.hp", "internal i32 Value() { return 21; }");
			Write(lib, "Math/twice.hp", "public i32 Twice(i32 value) { return value * 2; }");
			Write(lib, "Math/unused.hp", "i32 Value() { return 99; }");
			var resolver = new ProjectResolver(Path.Combine(fixture.FullName, "cache"), sdkVersion: "1.2.3");
			var graph = resolver.Restore(app);
			var compilation = new CompilerService().Compile(graph.ReadSources());
			Assert.That(compilation.Diagnostics, Is.Empty, string.Join(Environment.NewLine, compilation.Diagnostics));
			var calls = compilation.Program!.Functions.Single(function => function.Name == "App.Answer")
				.Blocks.SelectMany(block => block.Instructions)
				.OfType<IrInstruction.Call>()
				.ToArray();
			Assert.That(calls.Select(call => call.Function), Does.Contain("Lib.Math.Twice"));

			using var watcher = new ProjectWatcher(app);
			watcher.Update(graph);
			using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(5));
			await using var changes =
				watcher.Watch(TimeSpan.FromMilliseconds(30), cancellation.Token).GetAsyncEnumerator();
			Assert.That(await changes.MoveNextAsync(), Is.True);
			var pending = changes.MoveNextAsync().AsTask();
			Write(lib, "Math/twice.hp", "public i32 Twice(i32 value) { return value * 3; }");
			Assert.That(await pending, Is.True);

			Write(lib, "Math/twice.hp", "internal i32 Twice(i32 value) { return value * 3; }");
			var rejected = new CompilerService().Compile(resolver.Restore(app).ReadSources());
			Assert.That(rejected.Diagnostics.Single().Code, Is.EqualTo("HP2004"));
			Assert.That(rejected.Diagnostics.Single().Span.Path, Is.EqualTo(Path.Combine(app, "src", "main.hp")));
		}
		finally
		{
			DeleteFixture(fixture);
		}
	}

	[Test]
	public void GitDependenciesRemainPinnedUntilExplicitUpdate()
	{
		var fixture = Directory.CreateTempSubdirectory("hp-git-");

		try
		{
			var lib = Create(fixture.FullName, "lib", "Lib", "library");
			File.WriteAllText(Path.Combine(lib, ProjectManifest.FileName),
				"[project]\nversion = \"0.1.0\"\nsdk = \">=1.0.0 <2.0.0\"\n");
			Write(lib, "value.hp", "public i32 Value() { return 42; }");
			Git(lib, "init", "-b", "main");
			Git(lib, "config", "user.name", "Hot Potato test");
			Git(lib, "config", "user.email", "test@example.invalid");
			Git(lib, "config", "commit.gpgsign", "false");
			Git(lib, "add", ".");
			Git(lib, "commit", "-m", "Initial fixture");
			var first = Git(lib, "rev-parse", "HEAD");
			var app = Create(fixture.FullName,
				"app",
				"App",
				"application",
				"[dependencies]\nlib = { git = \"../lib\", branch = \"main\" }");
			Write(app, "main.hp", "import Lib; public i32 Answer() { return Value(); }");
			var resolver = new ProjectResolver(Path.Combine(fixture.FullName, "cache"), sdkVersion: "1.2.3");
			var lockPath = Path.Combine(app, ProjectManifest.LockFileName);
			Assert.That(() => resolver.ReadSnapshot(app),
				Throws.TypeOf<ProjectException>().With.Message.Contains("hotpotato restore"));
			Assert.That(File.Exists(lockPath), Is.False);
			Assert.That(Directory.Exists(Path.Combine(fixture.FullName, "cache")), Is.False);

			var graph = resolver.Restore(app);
			_ = File.ReadAllText(lockPath);
			var lockTime = File.GetLastWriteTimeUtc(lockPath);
			Assert.That(resolver.ReadSnapshot(app)
					.ReadSources()
					.Single(source => source.Package == "lib")
					.Source.Text,
				Does.Contain("42"));
			Assert.That(File.GetLastWriteTimeUtc(lockPath), Is.EqualTo(lockTime));
			Assert.That(File.ReadAllText(lockPath), Does.Contain(first));
			Assert.That(graph.Projects.Single(project => project.Manifest.Name == "lib").Cached, Is.True);
			Assert.That(graph.ReadSources().Single(source => source.Package == "lib").Source.Text, Does.Contain("42"));

			Write(lib, "value.hp", "public i32 Value() { return 43; }");
			Git(lib, "add", ".");
			Git(lib, "commit", "-m", "Update fixture");
			var second = Git(lib, "rev-parse", "HEAD");
			Assert.That(resolver.Restore(app).ReadSources().Single(source => source.Package == "lib").Source.Text,
				Does.Contain("42"));
			Assert.That(File.ReadAllText(lockPath), Does.Contain(first).And.Not.Contain(second));

			File.WriteAllText(Path.Combine(app, ProjectManifest.OverrideFileName),
				"[dependencies]\nlib = { path = \"../lib\" }");
			Assert.That(resolver.Restore(app).ReadSources().Single(source => source.Package == "lib").Source.Text,
				Does.Contain("43"));
			Assert.That(File.ReadAllText(lockPath), Does.Contain(first).And.Not.Contain(second));
			File.Delete(Path.Combine(app, ProjectManifest.OverrideFileName));

			var updated = resolver.Restore(app, update: true);
			Assert.That(updated.ReadSources().Single(source => source.Package == "lib").Source.Text,
				Does.Contain("43"));
			Assert.That(File.ReadAllText(lockPath), Does.Contain(second).And.Not.Contain(first));

			var snapshot = updated.Projects.Single(project => project.Manifest.Name == "lib").Manifest.Directory;
			var locked = File.ReadAllText(lockPath);
			Write(snapshot, "value.hp", "public i32 Value() { return 99; }");
			Assert.That(() => resolver.ReadSnapshot(app),
				Throws.TypeOf<ProjectException>()
					.With.Message.Contains(snapshot)
					.And.Message.Contains("hotpotato restore"));
			Assert.That(() => resolver.Restore(app),
				Throws.TypeOf<ProjectException>()
					.With.Message.Contains(snapshot)
					.And.Message.Contains("hotpotato restore"));
			Assert.That(File.ReadAllText(lockPath), Is.EqualTo(locked));
			Directory.Move(snapshot, Path.Combine(fixture.FullName, "damaged"));
			Assert.That(() => resolver.ReadSnapshot(app),
				Throws.TypeOf<ProjectException>().With.Message.Contains("hotpotato restore"));
			Assert.That(Directory.Exists(snapshot), Is.False);
			Assert.That(File.ReadAllText(lockPath), Is.EqualTo(locked));
			Assert.That(resolver.Restore(app).ReadSources().Single(source => source.Package == "lib").Source.Text,
				Does.Contain("43"));
			Assert.That(File.ReadAllText(lockPath), Is.EqualTo(locked));
		}
		finally
		{
			DeleteFixture(fixture);
		}
	}

	[Test]
	public void RejectsUnknownAndIndirectNamespaceImportsEvenWhenUnused()
	{
		var fixture = Directory.CreateTempSubdirectory("hp-import-");

		try
		{
			var app = Create(fixture.FullName,
				"app",
				"App",
				"application",
				"[dependencies]\nlib = { path = \"../lib\" }");
			var lib = Create(fixture.FullName,
				"lib",
				"Lib",
				"library",
				"[dependencies]\nother = { path = \"../other\" }");
			var other = Create(fixture.FullName, "other", "Other", "library");
			Write(lib, "Math/value.hp", "public i32 Value() { return 42; }");
			Write(other, "value.hp", "public i32 Value() { return 99; }");
			Write(app,
				"main.hp",
				"import Lib; import Does.Not.Exist; import Other; public i32 Answer() { return 42; }");
			var result =
				new CompilerService().Compile(new ProjectResolver(sdkVersion: "1.2.3").Restore(app).ReadSources());
			Assert.That(result.Diagnostics.Select(diagnostic => diagnostic.Code),
				Is.EqualTo(new[]
				{
					"HP2004", "HP2004"
				}));
			Assert.That(result.Diagnostics.Select(diagnostic => diagnostic.Message),
				Is.EqualTo(new[]
				{
					"Unknown or inaccessible namespace 'Does.Not.Exist'.", "Unknown or inaccessible namespace 'Other'."
				}));
		}
		finally
		{
			DeleteFixture(fixture);
		}
	}

	[Test]
	public void ReportsCyclesWithDependencyChain()
	{
		var fixture = Directory.CreateTempSubdirectory("hp-cycle-");

		try
		{
			var app = Create(fixture.FullName, "a", "A", "library", "[dependencies]\nb = { path = \"../b\" }");
			_ = Create(fixture.FullName, "b", "B", "library", "[dependencies]\na = { path = \"../a\" }");
			Assert.That(() => new ProjectResolver(sdkVersion: "1.2.3").Restore(app),
				Throws.TypeOf<ProjectException>().With.Message.Contains("a -> b -> a"));
		}
		finally
		{
			DeleteFixture(fixture);
		}
	}

	[Test]
	public void SourceRulesExcludeFilesAndDeriveNamespaces()
	{
		var fixture = Directory.CreateTempSubdirectory("hp-glob-");

		try
		{
			var app = Create(fixture.FullName,
				"app",
				"App",
				"application",
				"[sources]\nroot = \"code\"\nexclude = [\"Ignore/**\"]");
			Directory.CreateDirectory(Path.Combine(app, "code", "Math"));
			Directory.CreateDirectory(Path.Combine(app, "code", "Ignore"));
			File.WriteAllText(Path.Combine(app, "code", "Math", "Value.hp"), "public i32 Value() { return 42; }");
			File.WriteAllText(Path.Combine(app, "code", "Ignore", "Invalid.hp"), "invalid");
			var graph = new ProjectResolver(sdkVersion: "1.2.3").Restore(app);
			Assert.That(graph.ReadSources().Single().Namespace, Is.EqualTo("App.Math"));
			var existing = Path.Combine(app, "code", "Math", "Value.hp");
			var unsaved = Path.Combine(app, "code", "Math", "New.hp");
			var excluded = Path.Combine(app, "code", "Ignore", "New.hp");
			var overlays = new Dictionary<string, string>
			{
				[existing] = "public i32 Value() { return 43; }",
				[unsaved] = "public i32 Other() { return 44; }",
				[excluded] = "invalid",
			};
			var snapshot = graph.ReadSources(overlays);
			Assert.That(snapshot.Select(source => source.Namespace), Is.All.EqualTo("App.Math"));
			Assert.That(snapshot.Select(source => source.Source.Text), Is.EquivalentTo(overlays.Values.Take(2)));
			Assert.That(File.Exists(unsaved), Is.False);
			Assert.That(File.ReadAllText(existing), Does.Contain("42"));
		}
		finally
		{
			DeleteFixture(fixture);
		}
	}

	[TestCase(">=1.2.0 <2.0.0", "1.2.3+abcdef01", true)]
	[TestCase("^1.2.0", "1.9.0", true)]
	[TestCase("^1.2.0", "2.0.0", false)]
	[TestCase(">=0.1.0-alpha.14 <0.2.0", "0.1.0-alpha.15+abcdef01", true)]
	[TestCase(">=0.1.0 <0.2.0", "0.1.0-alpha.15", false)]
	public void EnforcesSdkRangeIgnoringBuildMetadata(string requirement, string sdkVersion, bool compatible)
	{
		var fixture = Directory.CreateTempSubdirectory("hp-sdk-");

		try
		{
			var app = Create(fixture.FullName, "app", "App", "application", sdk: requirement);
			var resolver = new ProjectResolver(sdkVersion: sdkVersion);

			if (compatible)
				Assert.That(resolver.Restore(app).Root.Name, Is.EqualTo("app"));
			else
				Assert.That(() => resolver.Restore(app),
					Throws.TypeOf<ProjectException>()
						.With.Message.Contains(requirement)
						.And.Message.Contains(sdkVersion));
		}
		finally
		{
			DeleteFixture(fixture);
		}
	}

	[Test]
	public void RejectsTransitiveLibraryIncompatibleWithActiveSdk()
	{
		var fixture = Directory.CreateTempSubdirectory("hp-sdk-dependency-");

		try
		{
			var app = Create(fixture.FullName,
				"app",
				"App",
				"application",
				"[dependencies]\nlib = { path = \"../lib\" }");
			_ = Create(fixture.FullName, "lib", "Lib", "library", sdk: "^2.0.0");

			Assert.That(() => new ProjectResolver(sdkVersion: "1.2.3").Restore(app),
				Throws.TypeOf<ProjectException>()
					.With.Message.Contains("app -> lib")
					.And.Message.Contains("^2.0.0")
					.And.Message.Contains("1.2.3"));
		}
		finally
		{
			DeleteFixture(fixture);
		}
	}

	[Test]
	public void RequiresExplicitSdkRange()
	{
		var fixture = Directory.CreateTempSubdirectory("hp-sdk-missing-");

		try
		{
			var app = Create(fixture.FullName, "app", "App", "application");
			var path = Path.Combine(app, ProjectManifest.FileName);
			File.WriteAllText(path,
				string.Join('\n',
					File.ReadLines(path).Where(line => !line.StartsWith("sdk", StringComparison.Ordinal))));

			Assert.That(() => ProjectManifest.Load(app),
				Throws.TypeOf<ProjectException>().With.Message.Contains("[project].sdk"));
		}
		finally
		{
			DeleteFixture(fixture);
		}
	}

	[Test]
	public void ReadsApplicationResourceLimits()
	{
		var fixture = Directory.CreateTempSubdirectory("hp-limits-");

		try
		{
			var app = Create(fixture.FullName,
				"app",
				"App",
				"application",
				"[limits]\ntimers = 0\nobjectBytes = 1024\ninstructions = 5000");
			var limits = ProjectManifest.Load(app).ResourceLimits;
			Assert.That(limits[ApplicationResourceLimit.Timers], Is.Zero);
			Assert.That(limits[ApplicationResourceLimit.ObjectBytes], Is.EqualTo(1024));
			Assert.That(limits[ApplicationResourceLimit.Instructions], Is.EqualTo(5000));

			foreach (var invalid in new[]
			         {
				         "timers = -1", "unknown = 1", "instructions = 0", "components = 0"
			         })
			{
				Create(fixture.FullName, "app", "App", "application", $"[limits]\n{invalid}");
				Assert.That(() => ProjectManifest.Load(app), Throws.TypeOf<ProjectException>());
			}

			var library = Create(fixture.FullName, "lib", "Lib", "library", "[limits]\ntimers = 1");
			Assert.That(() => ProjectManifest.Load(library), Throws.TypeOf<ProjectException>());
		}
		finally
		{
			DeleteFixture(fixture);
		}
	}

	internal static void DeleteFixture(DirectoryInfo fixture)
	{
		foreach (var file in fixture.EnumerateFiles("*", SearchOption.AllDirectories))
			if (file.IsReadOnly)
				file.IsReadOnly = false;
		fixture.Delete(true);
	}

	[Test]
	public void InfersProjectNameNamespaceAndTypeFromOwnIncludedSources()
	{
		var fixture = Directory.CreateTempSubdirectory("hp-project-defaults-");
		try
		{
			var root = fixture.CreateSubdirectory("42-clock_display");
			var code = root.CreateSubdirectory("code");
			var excluded = code.CreateSubdirectory("excluded");
			var manifest = Path.Combine(root.FullName, ProjectManifest.FileName);
			var settings = "[project]\nversion = \"0.1.0\"\nsdk = \"1.2.3\"\n" +
			               "[sources]\nroot = \"code\"\nexclude = [\"excluded/**\"]\n";
			File.WriteAllText(manifest, settings);
			File.WriteAllText(Path.Combine(code.FullName, "Helper.hp"),
				"// [EntryPoint]\npublic string Text() { return \"[EntryPoint]\"; }");
			var entry = "[EntryPoint, NonBlocking] public ComponentDescription Start() { return new App(); }";
			File.WriteAllText(Path.Combine(excluded.FullName, "Main.hp"), entry);
			var library = ProjectManifest.Load(root.FullName);
			Assert.That(library.Name, Is.EqualTo("42-clock_display"));
			Assert.That(library.Namespace, Is.EqualTo("_42ClockDisplay"));
			Assert.That(library.IsApplication, Is.False);

			File.WriteAllText(Path.Combine(code.CreateSubdirectory("Nested").FullName, "Main.hp"), entry);
			var application = ProjectManifest.Load(root.FullName);
			Assert.That(application.IsApplication, Is.True);

			File.WriteAllText(manifest, settings.Replace("[project]\n",
				"[project]\nname = \"custom-name\"\nnamespace = \"Explicit.Namespace\"\ntype = \"library\"\n"));
			var explicitSettings = ProjectManifest.Load(root.FullName);
			Assert.That(explicitSettings.Name, Is.EqualTo("custom-name"));
			Assert.That(explicitSettings.Namespace, Is.EqualTo("Explicit.Namespace"));
			Assert.That(explicitSettings.IsApplication, Is.False);
		}
		finally
		{
			DeleteFixture(fixture);
		}
	}

	private static string Create(string root,
		string name,
		string ns,
		string type,
		string extra = "",
		string sdk = ">=1.0.0 <2.0.0")
	{
		var directory = Path.Combine(root, name);
		Directory.CreateDirectory(Path.Combine(directory, "src"));
		File.WriteAllText(Path.Combine(directory, ProjectManifest.FileName),
			$"[project]\nname = \"{name}\"\nversion = \"0.1.0\"\n" +
			$"sdk = \"{sdk}\"\ntype = \"{type}\"\nnamespace = \"{ns}\"\n{extra}");

		return directory;
	}

	private static void Write(string project, string path, string code)
	{
		var file = Path.Combine(project, "src", path);
		Directory.CreateDirectory(Path.GetDirectoryName(file)!);
		File.WriteAllText(file, code);
	}

	private static string Git(string directory, params string[] arguments)
	{
		var start = new ProcessStartInfo("git")
		{
			WorkingDirectory = directory,
			UseShellExecute = false,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
		};
		foreach (var argument in arguments)
			start.ArgumentList.Add(argument);
		using var process = Process.Start(start)!;
		var output = process.StandardOutput.ReadToEndAsync();
		var error = process.StandardError.ReadToEndAsync();
		process.WaitForExit();
		Assert.That(process.ExitCode, Is.Zero, error.GetAwaiter().GetResult());

		return output.GetAwaiter().GetResult().Trim();
	}
}
