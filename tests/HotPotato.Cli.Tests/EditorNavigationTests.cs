using System.Text.Json;
using HotPotato.Cli.LanguageServer;
using HotPotato.Compiler;
using HotPotato.Projects;
using HotPotato.Syntax;
using NUnit.Framework;

namespace HotPotato.Cli.Tests;

public sealed class EditorNavigationTests
{
	[Test]
	public void ProtocolSupportsProjectAndSdkNavigationMarkdownSignatureHelpAndUnusedImports()
	{
		var fixture = Directory.CreateTempSubdirectory("hp-lsp-navigation-");
		try
		{
			var src = fixture.CreateSubdirectory("code");
			File.WriteAllText(Path.Combine(fixture.FullName, "README.md"), "Example project overview.");
			File.WriteAllText(Path.Combine(src.FullName, "README.md"), "Root namespace description.");
			var rendering = src.CreateSubdirectory("Rendering");
			File.WriteAllText(Path.Combine(rendering.FullName, "README.md"), "Rendering namespace description.");
			File.WriteAllText(Path.Combine(rendering.FullName, "Render.hp"), "public i32 RenderValue() { return 1; }");
			File.WriteAllText(Path.Combine(fixture.FullName, "hotpotato.toml"),
				$$"""
				[project]
				name = "editor"
				version = "0.1.0"
				sdk = "{{SdkSnapshot.Bundled.Version}}"
				type = "application"
				namespace = "Editor"

				[sources]
				root = "code"
				""");
			const string application = "import Core.Components; internal class Application : StatelessComponent {}";
			var appPath = Path.Combine(src.FullName, "Application.hp");
			File.WriteAllText(appPath, application);
			var appUri = new Uri(appPath).AbsoluteUri;
			var path = Path.Combine(src.FullName, "Main.hp");
			var uri = new Uri(path).AbsoluteUri;
			const string text = """
				import Core.Components;
				import Core.Time;
				import Editor;
				import Editor.Rendering;
				/// Adds two values.
				///
				/// The [left] is the first value.
				///
				/// The [right] is optional.
				public i32 Add(i32 left, {i32 right = 0}) { return left + right; }
				[EntryPoint]
				public ComponentDescription Start() { return new Application(); }
				public i32 Answer() { return Add(1, right: 2); }

				class Screen : StatefulComponent<ScreenState> {}
				class ScreenState : ComponentState<Screen, void> {
				    protected override List<ComponentDescription> DescribeChildren() { return []; }

				    /// Draws the [canvas].
				    [Pure]
				    public u32 Draw(
				        u32 canvas
				    ) { return canvas; }

				    public u32 Render() { return Draw(4); }
				}
				""";
			using var requests = new MemoryStream();
			using var responses = new MemoryStream();
			var transport = new MessageTransport(Stream.Null, requests);
			Send(transport, new { jsonrpc = "2.0", id = 1, method = "initialize", });
			Open(transport, uri, text);
			Request(transport, 2, "textDocument/definition", uri, text, "new Application", 5);
			Request(transport, 3, "textDocument/signatureHelp", uri, text, "right: 2", 7);
			Request(transport, 4, "textDocument/hover", uri, text, "return Add(1", 8);
			Request(transport, 9, "textDocument/hover", uri, text, "u32 Draw(", 5);
			Request(transport, 10, "textDocument/hover", uri, text, "return Draw(4", 8);
			Request(transport, 11, "textDocument/hover", uri, text, "import Editor;", 9);
			Request(transport, 12, "textDocument/hover", uri, text, "Editor.Rendering", 9);
			Open(transport, appUri, application);
			Request(transport, 5, "textDocument/definition", appUri, application, "StatelessComponent", 5);
			var importsPath = Path.Combine(src.FullName, "Imports.hp");
			var importsUri = new Uri(importsPath).AbsoluteUri;
			var importsText = "import Core.Ti";
			Open(transport, importsUri, importsText);
			Request(transport, 6, "textDocument/completion", importsUri, importsText, "Core.Ti", 7);
			Request(transport, 8, "textDocument/definition", uri, text, "[right]", 2);
			Open(transport, appUri, application);
			Send(transport, new { jsonrpc = "2.0", id = 7, method = "shutdown", });
			Send(transport, new { jsonrpc = "2.0", method = "exit", });
			requests.Position = 0;
			Assert.That(new Server(requests, responses, Path.Combine(fixture.FullName, "stubs")).Run(), Is.Zero);
			responses.Position = 0;
			var reader = new MessageTransport(responses, Stream.Null);
			var messages = new List<JsonElement>();
			while (reader.Read() is { } message)
				using (message)
					messages.Add(message.RootElement.Clone());

			JsonElement Result(int id) => messages.Single(message =>
				message.TryGetProperty("id", out var value) && value.GetInt32() == id).GetProperty("result");
			var diagnostics = messages.Where(message => message.TryGetProperty("method", out var method) &&
				method.GetString() == "textDocument/publishDiagnostics")
				.SelectMany(message => message.GetProperty("params").GetProperty("diagnostics").EnumerateArray());
			Assert.That(diagnostics.Any(diagnostic => diagnostic.GetProperty("code").GetString() == "HP2015" &&
			                                          diagnostic.GetProperty("severity").GetInt32() == 4 &&
			                                          diagnostic.GetProperty("tags")[0].GetInt32() == 1), Is.True);
			Assert.That(Result(2).GetProperty("uri").GetString(), Is.EqualTo(appUri));
			var signature = Result(3);
			Assert.That(signature.GetProperty("activeParameter").GetInt32(), Is.EqualTo(1));
			Assert.That(signature.GetProperty("signatures")[0].GetProperty("parameters")[1]
				.GetProperty("documentation").GetProperty("value").GetString(), Does.Contain("optional"));
			Assert.That(Result(4).GetProperty("contents").GetProperty("value").GetString(), Does.Contain("Adds two values"));
			Assert.That(Result(11).GetProperty("contents").GetProperty("value").GetString(),
				Does.Contain("Example project overview.").And.Contain("Root namespace description."));
			Assert.That(Result(12).GetProperty("contents").GetProperty("value").GetString(),
				Does.Contain("Rendering namespace description.").And.Not.Contain("Example project overview."));
			var declarationHover = Result(9).GetProperty("contents").GetProperty("value").GetString();
			Assert.That(declarationHover,
				Does.StartWith("```hp\n[Pure]\npublic u32 Draw(\n    u32 canvas\n);\n```")
					.And.Contain("Draws the").And.Contain("canvas")
					.And.Contain("**Effects:** [`Pure`](https://hot-potato.ricardoboss.dev/cli/v")
					.And.Contain("/language/effects/pure/)")
					.And.Contain("[`ReadOnly`]")
					.And.Contain("[`NoAlloc`]")
					.And.Not.Contain("NonBlocking"));
			Assert.That(Result(10).GetProperty("contents").GetProperty("value").GetString(),
				Is.EqualTo(declarationHover));
			var stub = new Uri(Result(5).GetProperty("uri").GetString()!).LocalPath;
			Assert.That(File.ReadAllText(stub), Does.Contain("StatelessComponent").And.Not.Contain("return []"));
			var sdkDirectory = Directory.GetParent(stub)!.Parent!.Parent!;
			Assert.That(File.ReadAllText(Path.Combine(sdkDirectory.FullName, "hotpotato.toml")), Does.Contain("namespace = \"Core\""));
			Assert.That(Path.GetRelativePath(sdkDirectory.FullName, stub).Replace('\\', '/'),
				Is.EqualTo("src/Components/StatelessComponent.hp"));
			Assert.That(Result(8).GetProperty("uri").GetString(), Is.EqualTo(uri));
			Assert.That(Result(6).EnumerateArray().Any(symbol =>
				symbol.GetProperty("label").GetString() == "Timers" && symbol.GetProperty("kind").GetInt32() == 9), Is.True);
			Assert.That(File.Exists(path), Is.False);
		}
		finally
		{
			fixture.Delete(recursive: true);
		}
	}

	[TestCase("Pure", "0.1.1-pre.2+12345678", "pure")]
	[TestCase("ReadOnly", "0.1.1", "read-only")]
	[TestCase("NoAlloc", "0.1.1+12345678", "no-alloc")]
	[TestCase("MayBlock", "0.1.1-pre.2", "may-block")]
	public void EffectLinksTargetTheReleaseDocumentation(string effect, string version, string page)
	{
		Assert.That(Server.EffectDocumentationLink(effect, version),
			Is.EqualTo($"[`{effect}`](https://hot-potato.ricardoboss.dev/cli/v0.1.1/language/effects/{page}/)"));
	}

	[Test]
	public void ProtocolShowsInferredGenericArgumentsButNotExplicitOnes()
	{
		var uri = new Uri(Path.Combine(Path.GetTempPath(), "hp-generic-hints.hp")).AbsoluteUri;
		const string text = """
			T Choose<T>(T a, T b) where T: copyable { return a; }
			u16 Answer() {
			    var inferred = Choose(<u8>42, <u16>1);
			    return Choose<u16>(inferred, 2);
			}
			""";
		using var requests = new MemoryStream();
		using var responses = new MemoryStream();
		var transport = new MessageTransport(Stream.Null, requests);
		Send(transport, new { jsonrpc = "2.0", id = 1, method = "initialize", });
		Open(transport, uri, text);
		Send(transport, new
		{
			jsonrpc = "2.0",
			id = 2,
			method = "textDocument/inlayHint",
			@params = new
			{
				textDocument = new { uri, },
				range = new { start = new { line = 0, character = 0, }, end = new { line = 4, character = 1, }, },
			},
		});
		Send(transport, new { jsonrpc = "2.0", id = 3, method = "shutdown", });
		Send(transport, new { jsonrpc = "2.0", method = "exit", });
		requests.Position = 0;
		Assert.That(new Server(requests, responses).Run(), Is.Zero);
		responses.Position = 0;
		var reader = new MessageTransport(responses, Stream.Null);
		while (reader.Read() is { } message)
		{
			using (message)
			{
				if (!message.RootElement.TryGetProperty("id", out var id) || id.GetInt32() != 2)
					continue;

				var hint = message.RootElement.GetProperty("result").EnumerateArray().Single();
				Assert.That(hint.GetProperty("label").GetString(), Is.EqualTo("<u16>"));
				Assert.That(hint.GetProperty("kind").GetInt32(), Is.EqualTo(1));
				Assert.That(hint.GetProperty("position").GetProperty("line").GetInt32(), Is.EqualTo(2));
				Assert.That(hint.GetProperty("position").GetProperty("character").GetInt32(), Is.EqualTo(25));

				return;
			}
		}

		Assert.Fail("No inlay hint response.");
	}

	[Test]
	public void ProtocolShowsInferredArrayConstLength()
	{
		var uri = new Uri(Path.Combine(Path.GetTempPath(), "hp-array-hints.hp")).AbsoluteUri;
		const string text = """
			u32 Size<T, N>(borrow T[N] values) where T: copyable where N: const u32 { return N; }
			u32 Answer() {
			    return Size([<u8>7, <u8>8, <u8>9]);
			}
			""";
		using var requests = new MemoryStream();
		using var responses = new MemoryStream();
		var transport = new MessageTransport(Stream.Null, requests);
		Send(transport, new { jsonrpc = "2.0", id = 1, method = "initialize", });
		Open(transport, uri, text);
		Send(transport, new
		{
			jsonrpc = "2.0",
			id = 2,
			method = "textDocument/inlayHint",
			@params = new
			{
				textDocument = new { uri, },
				range = new { start = new { line = 0, character = 0, }, end = new { line = 3, character = 1, }, },
			},
		});
		Send(transport, new { jsonrpc = "2.0", id = 3, method = "shutdown", });
		Send(transport, new { jsonrpc = "2.0", method = "exit", });
		requests.Position = 0;
		Assert.That(new Server(requests, responses).Run(), Is.Zero);
		responses.Position = 0;
		var reader = new MessageTransport(responses, Stream.Null);
		while (reader.Read() is { } message)
		{
			using (message)
			{
				if (!message.RootElement.TryGetProperty("id", out var id) || id.GetInt32() != 2)
					continue;

				var hint = message.RootElement.GetProperty("result").EnumerateArray()
					.Single(item => item.GetProperty("kind").GetInt32() == 1);
				Assert.That(hint.GetProperty("label").GetString(), Is.EqualTo("<u8, 3>"));
				Assert.That(hint.GetProperty("position").GetProperty("line").GetInt32(), Is.EqualTo(2));
				Assert.That(hint.GetProperty("position").GetProperty("character").GetInt32(), Is.EqualTo(15));

				return;
			}
		}

		Assert.Fail("No array inlay hint response.");
	}

	[Test]
	public void ProtocolShowsBothInferredBorrowModesAndFixesRedundantBorrows()
	{
		var uri = new Uri(Path.Combine(Path.GetTempPath(), "hp-borrow-hints.hp")).AbsoluteUri;
		const string text = """
			[MayBlock] void Wait() {}
			void Indirect() { Wait(); }
			void Push(borrow mutable List<u32> values) { values.Add(1); }
			u32 Read(borrow List<u32> values) { return values[0]; }
			void Run() {
			    var values = new List<u32>();
			    Push(values);
			    Push(borrow /* keep */ mutable values);
			    _ = Read(values);
			    _ = Read(borrow values);
			    Push(values);
			}
			""";
		using var requests = new MemoryStream();
		using var responses = new MemoryStream();
		var transport = new MessageTransport(Stream.Null, requests);
		Send(transport, new { jsonrpc = "2.0", id = 1, method = "initialize", });
		Open(transport, uri, text);
		Send(transport, new
		{
			jsonrpc = "2.0",
			id = 2,
			method = "textDocument/inlayHint",
			@params = new
			{
				textDocument = new { uri, },
				range = new { start = new { line = 0, character = 0, }, end = new { line = 10, character = 0, }, },
			},
		});
		Request(transport, 6, "textDocument/hover", uri, text, "void Indirect", 6);
		Request(transport, 7, "textDocument/hover", uri, text, "void Push", 6);
		foreach (var (id, line) in new[] { (4, 7), (5, 9), })
			Send(transport, new
			{
				jsonrpc = "2.0",
				id,
				method = "textDocument/codeAction",
				@params = new
				{
					textDocument = new { uri, },
					range = new { start = new { line, character = 0, }, end = new { line, character = 35, }, },
				},
			});

		Send(transport, new { jsonrpc = "2.0", id = 3, method = "shutdown", });
		Send(transport, new { jsonrpc = "2.0", method = "exit", });
		requests.Position = 0;
		Assert.That(new Server(requests, responses).Run(), Is.Zero);
		responses.Position = 0;
		var reader = new MessageTransport(responses, Stream.Null);
		var messages = new List<JsonElement>();
		while (reader.Read() is { } message)
			using (message)
				messages.Add(message.RootElement.Clone());

		JsonElement Result(int id) => messages.Single(message =>
			message.TryGetProperty("id", out var value) && value.GetInt32() == id).GetProperty("result");
		Assert.That(Result(1).GetProperty("capabilities").GetProperty("inlayHintProvider").GetBoolean(), Is.True);
		Assert.That(Result(6).GetProperty("contents").GetProperty("value").GetString(),
			Does.Contain("[`MayBlock`]").And.Not.Contain("NonBlocking"));
		Assert.That(Result(7).GetProperty("contents").GetProperty("value").GetString(), Does.Not.Contain("**Effects:**"));
		var hints = Result(2).EnumerateArray().ToArray();
		Assert.That(hints, Has.Length.EqualTo(3));
		var effect = hints.Single(hint => hint.GetProperty("label").GetString() == "[MayBlock]");
		Assert.That(effect.GetProperty("position").GetProperty("line").GetInt32(), Is.EqualTo(1));
		hints = [.. hints.Where(hint => hint.GetProperty("label").GetString() != "[MayBlock]")];
		Assert.That(hints.Select(hint => hint.GetProperty("kind").GetInt32()), Is.All.EqualTo(2));
		Assert.That(hints[0].GetProperty("label").GetString(), Is.EqualTo("borrow mutable"));
		Assert.That(hints[0].GetProperty("position").GetProperty("line").GetInt32(), Is.EqualTo(6));
		Assert.That(hints[0].GetProperty("position").GetProperty("character").GetInt32(), Is.EqualTo(9));
		Assert.That(hints[1].GetProperty("label").GetString(), Is.EqualTo("borrow"));
		Assert.That(hints[1].GetProperty("position").GetProperty("line").GetInt32(), Is.EqualTo(8));
		Assert.That(hints[1].GetProperty("position").GetProperty("character").GetInt32(), Is.EqualTo(13));

		var diagnostics = messages.Single(message =>
			message.TryGetProperty("method", out var method) && method.GetString() == "textDocument/publishDiagnostics")
			.GetProperty("params").GetProperty("diagnostics").EnumerateArray()
			.Where(diagnostic => diagnostic.GetProperty("code").GetString() == EditorDiagnosticCodes.RedundantBorrow)
			.ToArray();
		Assert.That(diagnostics, Has.Length.EqualTo(2));
		Assert.That(diagnostics.Select(diagnostic => diagnostic.GetProperty("severity").GetInt32()), Is.All.EqualTo(4));
		Assert.That(diagnostics.All(diagnostic => diagnostic.GetProperty("tags")[0].GetInt32() == 1), Is.True);

		var lines = text.Split('\n');
		foreach (var id in new[] { 4, 5, })
		{
			var action = Result(id).EnumerateArray().Single(item => item.GetProperty("title").GetString() == "Remove redundant borrow");
			var edits = action.GetProperty("edit").GetProperty("changes").GetProperty(uri).EnumerateArray().Reverse();
			foreach (var edit in edits)
			{
				var range = edit.GetProperty("range");
				var start = range.GetProperty("start");
				var end = range.GetProperty("end");
				var line = start.GetProperty("line").GetInt32();
				Assert.That(end.GetProperty("line").GetInt32(), Is.EqualTo(line));
				lines[line] = lines[line][..start.GetProperty("character").GetInt32()] +
				              edit.GetProperty("newText").GetString() +
				              lines[line][end.GetProperty("character").GetInt32()..];
			}
		}

		Assert.That(lines[7], Is.EqualTo("    Push(/* keep */ values);"));
		Assert.That(lines[9], Is.EqualTo("    _ = Read(values);"));
		Assert.That(new CompilerService().Compile(string.Join("\n", lines), reportEditorHints: true).Diagnostics,
			Is.Empty);
		Assert.That(new CompilerService().Compile(text).Diagnostics, Is.Empty);
	}

	[Test]
	public void ProtocolRemovesRedundantEffectAnnotationsAndPreservesCommentsAndContracts()
	{
		var uri = new Uri(Path.Combine(Path.GetTempPath(), "hp-effect-fixes.hp")).AbsoluteUri;
		const string text = """
			[Pure, NoAlloc]
			u32 Calculate() { return 42; }
			[Pure, /* keep */ MayBlock, NoAlloc] void DeclaredBlocking() {}
			[Pure] public u32 PublicApi() { return Calculate(); }
			""";
		using var requests = new MemoryStream();
		using var responses = new MemoryStream();
		var transport = new MessageTransport(Stream.Null, requests);
		Send(transport, new { jsonrpc = "2.0", id = 1, method = "initialize", });
		Open(transport, uri, text);
		Send(transport, new
		{
			jsonrpc = "2.0",
			id = 2,
			method = "textDocument/codeAction",
			@params = new
			{
				textDocument = new { uri, },
				range = new { start = new { line = 0, character = 0, }, end = new { line = 0, character = 15, }, },
			},
		});
		Send(transport, new { jsonrpc = "2.0", id = 3, method = "shutdown", });
		Send(transport, new { jsonrpc = "2.0", method = "exit", });
		requests.Position = 0;
		Assert.That(new Server(requests, responses).Run(), Is.Zero);
		responses.Position = 0;
		var reader = new MessageTransport(responses, Stream.Null);
		var messages = new List<JsonElement>();
		while (reader.Read() is { } message)
			using (message)
				messages.Add(message.RootElement.Clone());

		var diagnostics = messages.Single(message =>
			message.TryGetProperty("method", out var method) && method.GetString() == "textDocument/publishDiagnostics")
			.GetProperty("params").GetProperty("diagnostics").EnumerateArray().ToArray();
		Assert.That(diagnostics, Has.Length.EqualTo(3));
		Assert.That(diagnostics.All(diagnostic =>
			diagnostic.GetProperty("code").GetString() == EditorDiagnosticCodes.RedundantEffect &&
			diagnostic.GetProperty("severity").GetInt32() == 4 &&
			diagnostic.GetProperty("tags")[0].GetInt32() == 1), Is.True);
		var actions = messages.Single(message =>
			message.TryGetProperty("id", out var id) && id.GetInt32() == 2).GetProperty("result").EnumerateArray()
			.ToDictionary(action => action.GetProperty("title").GetString()!);
		Assert.That(actions, Does.ContainKey("Remove redundant effect annotation"));
		var edits = actions["Remove all redundant effect annotations in file"]
			.GetProperty("edit").GetProperty("changes").GetProperty(uri).EnumerateArray().Reverse();
		var source = new SourceText(text);
		var updated = text;
		foreach (var edit in edits)
		{
			var range = edit.GetProperty("range");
			var start = Offset(range.GetProperty("start"));
			var end = Offset(range.GetProperty("end"));
			updated = updated[..start] + edit.GetProperty("newText").GetString() + updated[end..];
		}

		Assert.That(updated, Does.StartWith("u32 Calculate()").And.Contain("/* keep */").And.Contain("MayBlock")
			.And.Contain("[Pure] public u32 PublicApi()").And.Not.Contain("NoAlloc"));
		Assert.That(new CompilerService().Compile(updated, reportEditorHints: true).Diagnostics, Is.Empty);

		int Offset(JsonElement position) =>
			source.SpanAt(position.GetProperty("line").GetInt32() + 1,
				position.GetProperty("character").GetInt32() + 1, 0).Start;
	}

	[Test]
	public void ProtocolOffersScopedFixAllAcrossClosedProjectSourcesAndUnsavedOverlays()
	{
		var fixture = Directory.CreateTempSubdirectory("hp-fix-all-");
		try
		{
			File.WriteAllText(Path.Combine(fixture.FullName, "hotpotato.toml"),
				$$"""
				[project]
				name = "fixall"
				version = "0.1.0"
				sdk = "{{SdkSnapshot.Bundled.Version}}"
				namespace = "FixAll"
				[sources]
				root = "src"
				[dependencies]
				dependency = { path = "dependency" }
				""");
			var dependency = fixture.CreateSubdirectory("dependency");
			File.WriteAllText(Path.Combine(dependency.FullName, "hotpotato.toml"),
				$$"""
				[project]
				name = "dependency"
				version = "0.1.0"
				sdk = "{{SdkSnapshot.Bundled.Version}}"
				namespace = "Dependency"
				[sources]
				root = "src"
				""");
			var dependencyPath = Path.Combine(dependency.CreateSubdirectory("src").FullName, "Library.hp");
			File.WriteAllText(dependencyPath, "void Insert(borrow mutable List<u32> values) { values.Add(1); } void Use() { var values = new List<u32>(); Insert(borrow mutable values); } [Pure] u32 DependencyEffect() { return 1; }");
			var src = fixture.CreateSubdirectory("src");
			var folder = src.CreateSubdirectory("Feature");
			var mainPath = Path.Combine(folder.FullName, "Main.hp");
			var otherPath = Path.Combine(folder.FullName, "Other.hp");
			var outsidePath = Path.Combine(src.FullName, "Elsewhere.hp");
			const string main = """
				void Push(borrow mutable List<u32> values) { values.Add(1); }
				void Run() {
				    var values = new List<u32>();
				    Push(borrow /* keep */ mutable values);
				    Push(borrow mutable values);
				}
				[Pure] u32 MainEffect() { return 1; }
				[NoAlloc] u32 SecondEffect() { return 2; }
				""";
			const string other = """
				void Read(borrow List<u32> values) { _ = values[0]; }
				void Use() { var values = new List<u32>(); Read(borrow values); }
				[Pure] u32 OtherEffect() { return 3; }
				""";
			const string outside = """
				void Insert(borrow mutable List<u32> values) { values.Add(1); }
				void Elsewhere() { var values = new List<u32>(); Insert(borrow mutable values); }
				[Pure] u32 OutsideEffect() { return 4; }
				""";
			File.WriteAllText(mainPath, main.Replace("Push(borrow mutable values);", "Push(values);", StringComparison.Ordinal));
			File.WriteAllText(otherPath, other);
			File.WriteAllText(outsidePath, outside);
			var uri = new Uri(mainPath).AbsoluteUri;
			using var requests = new MemoryStream();
			using var responses = new MemoryStream();
			var transport = new MessageTransport(Stream.Null, requests);
			Send(transport, new { jsonrpc = "2.0", id = 1, method = "initialize", });
			Open(transport, uri, main);
			Send(transport, new
			{
				jsonrpc = "2.0",
				id = 2,
				method = "textDocument/codeAction",
				@params = new
				{
					textDocument = new { uri, },
					range = new { start = new { line = 3, character = 9, }, end = new { line = 3, character = 15, }, },
					context = new { only = new[] { "quickfix" }, },
				},
			});
			Send(transport, new
			{
				jsonrpc = "2.0",
				id = 4,
				method = "textDocument/codeAction",
				@params = new
				{
					textDocument = new { uri, },
					range = new { start = new { line = 6, character = 0, }, end = new { line = 6, character = 6, }, },
					context = new { only = new[] { "quickfix" }, },
				},
			});
			Send(transport, new { jsonrpc = "2.0", id = 3, method = "shutdown", });
			Send(transport, new { jsonrpc = "2.0", method = "exit", });
			requests.Position = 0;
			Assert.That(new Server(requests, responses).Run(), Is.Zero);
			responses.Position = 0;
			var reader = new MessageTransport(responses, Stream.Null);
			var actions = new Dictionary<string, JsonElement>();
			while (reader.Read() is { } message)
				using (message)
					if (message.RootElement.TryGetProperty("id", out var id) && id.GetInt32() is 2 or 4)
						foreach (var action in message.RootElement.GetProperty("result").EnumerateArray())
							actions.Add(action.GetProperty("title").GetString()!, action.GetProperty("edit").GetProperty("changes").Clone());

			var fileChanges = actions["Remove all redundant borrows in file"];
			Assert.That(fileChanges.EnumerateObject().Select(property => property.Name), Is.EqualTo(new[] { uri }));
			Assert.That(fileChanges.GetProperty(uri).GetArrayLength(), Is.EqualTo(4));
			var directoryChanges = actions["Remove all redundant borrows in directory"];
			Assert.That(directoryChanges.EnumerateObject().Select(property => property.Name),
				Is.EquivalentTo(new[] { uri, new Uri(otherPath).AbsoluteUri }));
			var projectChanges = actions["Remove all redundant borrows in project"];
			Assert.That(projectChanges.EnumerateObject().Select(property => property.Name),
				Is.EquivalentTo(new[] { uri, new Uri(otherPath).AbsoluteUri, new Uri(outsidePath).AbsoluteUri }));
			var effectFileChanges = actions["Remove all redundant effect annotations in file"];
			Assert.That(effectFileChanges.EnumerateObject().Select(property => property.Name), Is.EqualTo(new[] { uri }));
			Assert.That(effectFileChanges.GetProperty(uri).GetArrayLength(), Is.EqualTo(2));
			var effectDirectoryChanges = actions["Remove all redundant effect annotations in directory"];
			Assert.That(effectDirectoryChanges.EnumerateObject().Select(property => property.Name),
				Is.EquivalentTo(new[] { uri, new Uri(otherPath).AbsoluteUri }));
			var effectProjectChanges = actions["Remove all redundant effect annotations in project"];
			Assert.That(effectProjectChanges.EnumerateObject().Select(property => property.Name),
				Is.EquivalentTo(new[] { uri, new Uri(otherPath).AbsoluteUri, new Uri(outsidePath).AbsoluteUri }));
			var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
			var overlays = new Dictionary<string, string>(comparer);
			foreach (var change in projectChanges.EnumerateObject())
			{
				var path = new Uri(change.Name).LocalPath;
				var text = comparer.Equals(path, mainPath) ? main : File.ReadAllText(path);
				var source = new SourceText(text, path);
				foreach (var edit in change.Value.EnumerateArray().Reverse())
				{
					var range = edit.GetProperty("range");
					var start = Offset(source, range.GetProperty("start"));
					var end = Offset(source, range.GetProperty("end"));
					text = text[..start] + edit.GetProperty("newText").GetString() + text[end..];
				}

				overlays.Add(path, text);
			}

			foreach (var change in effectProjectChanges.EnumerateObject())
			{
				var path = new Uri(change.Name).LocalPath;
				var text = overlays[path];
				var source = new SourceText(text, path);
				foreach (var edit in change.Value.EnumerateArray().Reverse())
				{
					var range = edit.GetProperty("range");
					var start = Offset(source, range.GetProperty("start"));
					var end = Offset(source, range.GetProperty("end"));
					text = text[..start] + edit.GetProperty("newText").GetString() + text[end..];
				}

				overlays[path] = text;
			}

			var graph = new ProjectResolver().ReadSnapshot(fixture.FullName);
			var service = new CompilerService(graph.ResolveTarget(), graph.Sdk);
			var sources = graph.ReadSources(overlays);
			Assert.That(service.Compile(sources).Succeeded, Is.True);
			var result = service.Compile(sources, reportEditorHints: true);
			Assert.That(result.Diagnostics.All(diagnostic => diagnostic.IsWarning), Is.True);
			Assert.That(result.Diagnostics.Where(diagnostic => diagnostic.Code == EditorDiagnosticCodes.RedundantBorrow)
				.Select(diagnostic => diagnostic.Span.Path), Is.EqualTo(new[] { dependencyPath }));
			Assert.That(result.Diagnostics.Where(diagnostic => diagnostic.Code == EditorDiagnosticCodes.RedundantEffect)
				.Select(diagnostic => diagnostic.Span.Path), Is.EqualTo(new[] { dependencyPath }));
			Assert.That(overlays[mainPath], Does.Contain("Push(/* keep */ values);").And.Contain("Push(values);")
				.And.Not.Contain("[Pure]").And.Not.Contain("[NoAlloc]"));
			Assert.That(File.ReadAllText(mainPath), Does.Contain("Push(values);"));
			Assert.That(File.ReadAllText(otherPath), Is.EqualTo(other));
			Assert.That(File.ReadAllText(outsidePath), Is.EqualTo(outside));
		}
		finally
		{
			fixture.Delete(recursive: true);
		}

		static int Offset(SourceText source, JsonElement position) =>
			source.SpanAt(position.GetProperty("line").GetInt32() + 1, position.GetProperty("character").GetInt32() + 1, 0).Start;
	}

	[Test]
	public void ProtocolProvidesHierarchicalDocumentSymbolsWhileEditing()
	{
		var uri = new Uri(Path.Combine(Path.GetTempPath(), "hp-document-symbols.hp")).AbsoluteUri;
		const string text = """
			import Core.Components;
			class Clock : StatefulComponent<ClockState> {
			    public u32 Count { get; init; }
			}
			class ClockState : ComponentState<Clock, void> {
			    public u32 Count { get; private set; } = 0;
			    public u32 Read() {
			        return Count + ;
			    }
			    public override Result<void, void> Initialize() { return Ok(); }
			    public virtual u32 Value() { return 7; }
			}
			enum Outcome { Ready, Error }
			struct Packet { public u32 Value; }
			u32 Helper() { return 7; }
			""";
		using var requests = new MemoryStream();
		using var responses = new MemoryStream();
		var transport = new MessageTransport(Stream.Null, requests);
		Send(transport, new { jsonrpc = "2.0", id = 1, method = "initialize", });
		Open(transport, uri, text);
		Send(transport, new
		{
			jsonrpc = "2.0",
			id = 2,
			method = "textDocument/documentSymbol",
			@params = new { textDocument = new { uri, }, },
		});
		Send(transport, new { jsonrpc = "2.0", id = 3, method = "shutdown", });
		Send(transport, new { jsonrpc = "2.0", method = "exit", });
		requests.Position = 0;
		Assert.That(new Server(requests, responses).Run(), Is.Zero);
		responses.Position = 0;
		var reader = new MessageTransport(responses, Stream.Null);
		var messages = new List<JsonElement>();
		while (reader.Read() is { } message)
			using (message)
				messages.Add(message.RootElement.Clone());

		JsonElement Result(int id) => messages.Single(message =>
			message.TryGetProperty("id", out var value) && value.GetInt32() == id).GetProperty("result");
		Assert.That(Result(1).GetProperty("capabilities").GetProperty("documentSymbolProvider").GetBoolean(), Is.True);
		var symbols = Result(2).EnumerateArray().ToArray();
		Assert.That(symbols.Select(Name), Is.EqualTo(new[] { "Clock", "ClockState", "Outcome", "Packet", "Helper" }));
		Assert.That(symbols.Select(Kind), Is.EqualTo(new[] { 5, 5, 10, 23, 12 }));
		var state = symbols[1].GetProperty("children").EnumerateArray().ToArray();
		Assert.That(state.Select(Name), Is.EqualTo(new[] { "Count", "Read", "Initialize", "Value" }));
		Assert.That(state.Select(Kind), Is.EqualTo(new[] { 7, 6, 6, 6 }));
		Assert.That(symbols[2].GetProperty("children").EnumerateArray().Select(Name),
			Is.EqualTo(new[] { "Ready", "Error" }));
		Assert.That(symbols[3].GetProperty("children").EnumerateArray().Select(Name), Is.EqualTo(new[] { "Value" }));
		var selection = state[1].GetProperty("selectionRange");
		var start = selection.GetProperty("start");
		var end = selection.GetProperty("end");
		Assert.That(start.GetProperty("line").GetInt32(), Is.EqualTo(6));
		Assert.That(start.GetProperty("character").GetInt32(), Is.EqualTo(15));
		Assert.That(end.GetProperty("character").GetInt32(), Is.EqualTo(19));
		Assert.That(state[1].GetProperty("range").GetProperty("end").GetProperty("line").GetInt32(),
			Is.EqualTo(8));

		Assert.That(state[2].GetProperty("selectionRange").GetProperty("start").GetProperty("character").GetInt32(),
			Is.EqualTo(39));

		static string? Name(JsonElement symbol) => symbol.GetProperty("name").GetString();
		static int Kind(JsonElement symbol) => symbol.GetProperty("kind").GetInt32();
	}

	[TestCase("\n")]
	[TestCase("\r\n")]
	public void ProtocolFormatsOnlyModifiedLines(string newline)
	{
		var uri = new Uri(Path.Combine(Path.GetTempPath(), "hp-formatting.hp")).AbsoluteUri;
		var text = string.Join(newline, "i32 F(){", "if (true)", "return 1+2;", "return 0;", "}");
		using var requests = new MemoryStream();
		using var responses = new MemoryStream();
		var transport = new MessageTransport(Stream.Null, requests);
		Send(transport, new { jsonrpc = "2.0", id = 1, method = "initialize", });
		Open(transport, uri, text);
		Send(transport, new
		{
			jsonrpc = "2.0",
			id = 2,
			method = "textDocument/rangeFormatting",
			@params = new
			{
				textDocument = new { uri, },
				range = new { start = new { line = 2, character = 0, }, end = new { line = 3, character = 0, }, },
				options = new { tabSize = 4, insertSpaces = true, },
			},
		});
		Send(transport, new
		{
			jsonrpc = "2.0",
			id = 3,
			method = "textDocument/formatting",
			@params = new { textDocument = new { uri, }, options = new { tabSize = 4, insertSpaces = true, }, },
		});
		Send(transport, new { jsonrpc = "2.0", id = 4, method = "shutdown", });
		Send(transport, new { jsonrpc = "2.0", method = "exit", });
		requests.Position = 0;
		Assert.That(new Server(requests, responses).Run(), Is.Zero);
		responses.Position = 0;
		var reader = new MessageTransport(responses, Stream.Null);
		var messages = new Dictionary<int, JsonElement>();
		while (reader.Read() is { } message)
			using (message)
				if (message.RootElement.TryGetProperty("id", out var id))
					messages.Add(id.GetInt32(), message.RootElement.GetProperty("result").Clone());

		var capabilities = messages[1].GetProperty("capabilities");
		Assert.That(capabilities.GetProperty("documentFormattingProvider").GetBoolean(), Is.True);
		Assert.That(capabilities.GetProperty("documentRangeFormattingProvider").GetBoolean(), Is.True);
		var edit = messages[2].EnumerateArray().Single();
		Assert.That(edit.GetProperty("newText").GetString(), Is.EqualTo("        return 1 + 2;"));
		var range = edit.GetProperty("range");
		Assert.That(range.GetProperty("start").GetProperty("line").GetInt32(), Is.EqualTo(2));
		Assert.That(range.GetProperty("start").GetProperty("character").GetInt32(), Is.Zero);
		Assert.That(range.GetProperty("end").GetProperty("line").GetInt32(), Is.EqualTo(2));
		Assert.That(range.GetProperty("end").GetProperty("character").GetInt32(), Is.EqualTo(11));
		Assert.That(messages[3].GetArrayLength(), Is.EqualTo(4));
	}

	private static void Open(MessageTransport transport, string uri, string text) => Send(transport, new
	{
		jsonrpc = "2.0",
		method = "textDocument/didOpen",
		@params = new { textDocument = new { uri, text, version = 1, languageId = "hot-potato", }, },
	});

	private static void Request(MessageTransport transport, int id, string method, string uri, string text, string at, int plus)
	{
		var offset = text.IndexOf(at, StringComparison.Ordinal) + plus;
		var line = text[..offset].Count(ch => ch == '\n');
		var character = offset - text[..offset].LastIndexOf('\n') - 1;
		Send(transport, new
		{
			jsonrpc = "2.0",
			id,
			method,
			@params = new { textDocument = new { uri, }, position = new { line, character, }, },
		});
	}

	private static void Send<T>(MessageTransport transport, T message) =>
		transport.Send(JsonSerializer.SerializeToUtf8Bytes(message));
}
