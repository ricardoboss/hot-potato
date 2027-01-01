using System.Diagnostics;
using System.Text.Json;
using HotPotato.Cli.LanguageServer;
using HotPotato.Compiler;
using NUnit.Framework;

namespace HotPotato.Cli.Tests;

public sealed class LanguageServerTests
{
	[Test]
	public async Task PublishesVersionedDiagnosticsAndCompletesUnsavedProjectSource()
	{
		var fixture = Directory.CreateTempSubdirectory("hp-lsp-");

		try
		{
			var src = fixture.CreateSubdirectory("src");
			File.WriteAllText(Path.Combine(fixture.FullName, "hotpotato.toml"),
				$$"""
				[project]
				name = "editor"
				version = "0.1.0"
				sdk = "{{SdkSnapshot.Bundled.Version}}"
				type = "library"
				namespace = "Editor"
				""");
			var path = Path.Combine(src.FullName, "New.hp");
			var uri = new Uri(path).AbsoluteUri;
			var incomplete = "import Core.Timers; public Result<void, TimerError> F() { " +
			                 "var timer = try Timer.Create(); timer. }";
			var fixedText = "public i32 Value() { return 42; }";
			using var requests = new MemoryStream();
			var transport = new MessageTransport(Stream.Null, requests);
			Send(transport,
				new
				{
					jsonrpc = "2.0",
					id = 1,
					method = "initialize",
				});
			Send(transport,
				new
				{
					jsonrpc = "2.0",
					method = "textDocument/didOpen",
					@params = new
					{
						textDocument = new
						{
							uri,
							languageId = "hot-potato",
							version = 1,
							text = incomplete,
						},
					},
				});
			Send(transport,
				new
				{
					jsonrpc = "2.0",
					id = 2,
					method = "textDocument/completion",
					@params = new
					{
						textDocument = new
						{
							uri,
						},
						position = new
						{
							line = 0,
							character = incomplete.IndexOf("timer. ", StringComparison.Ordinal) + 6,
						},
					},
				});
			Send(transport,
				new
				{
					jsonrpc = "2.0",
					method = "textDocument/didChange",
					@params = new
					{
						textDocument = new
						{
							uri,
							version = 2,
						},
						contentChanges = new[]
						{
							new
							{
								text = fixedText,
							},
						},
					},
				});
			Send(transport,
				new
				{
					jsonrpc = "2.0",
					method = "textDocument/didClose",
					@params = new
					{
						textDocument = new
						{
							uri,
						},
					},
				});
			Send(transport,
				new
				{
					jsonrpc = "2.0",
					id = 3,
					method = "shutdown",
				});
			Send(transport,
				new
				{
					jsonrpc = "2.0",
					method = "exit",
				});
			requests.Position = 0;

			var cli = Path.Combine(TestContext.CurrentContext.TestDirectory, "Cli", "hotpotato.dll");
			var start = new ProcessStartInfo("dotnet")
			{
				RedirectStandardInput = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				UseShellExecute = false,
				CreateNoWindow = true,
			};
			start.ArgumentList.Add(cli);
			start.ArgumentList.Add("lsp");
			using var process = Process.Start(start)!;
			using var responses = new MemoryStream();
			var responseTask = process.StandardOutput.BaseStream.CopyToAsync(responses);
			var errorTask = process.StandardError.ReadToEndAsync();
			await requests.CopyToAsync(process.StandardInput.BaseStream);
			process.StandardInput.Close();
			using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));

			try
			{
				await process.WaitForExitAsync(timeout.Token);
			}
			finally
			{
				if (!process.HasExited)
					process.Kill();
			}

			await responseTask;
			Assert.That(process.ExitCode, Is.Zero, await errorTask);

			responses.Position = 0;
			var reader = new MessageTransport(responses, Stream.Null);
			var messages = new List<JsonElement>();
			while (reader.Read() is { } message)
				using (message)
					messages.Add(message.RootElement.Clone());

			Assert.That(messages[0].GetProperty("id").GetInt32(), Is.EqualTo(1));
			var error = messages[1].GetProperty("params");
			Assert.That(error.GetProperty("version").GetInt32(), Is.EqualTo(1));
			Assert.That(error.GetProperty("diagnostics").GetArrayLength(), Is.GreaterThan(0));
			var names = messages[2]
				.GetProperty("result")
				.EnumerateArray()
				.Select(candidate => candidate.GetProperty("label").GetString())
				.ToArray();
			Assert.That(names, Does.Contain("StartPeriodic").And.Not.Contain("Create"));
			Assert.That(messages[3].GetProperty("params").GetProperty("version").GetInt32(), Is.EqualTo(2));
			Assert.That(messages[3].GetProperty("params").GetProperty("diagnostics").GetArrayLength(), Is.Zero);
			Assert.That(messages[4].GetProperty("params").GetProperty("diagnostics").GetArrayLength(), Is.Zero);
			Assert.That(messages[5].GetProperty("id").GetInt32(), Is.EqualTo(3));
			Assert.That(File.Exists(path), Is.False);
			Assert.That(File.Exists(Path.Combine(fixture.FullName, "hotpotato.lock")), Is.False);
			Assert.That(Directory.Exists(Path.Combine(fixture.FullName, "build")), Is.False);
		}
		finally
		{
			fixture.Delete(recursive: true);
		}
	}

	[Test]
	public void ProvidesImportCodeActionAndCompletionEditsForUnopenedProjectFile()
	{
		var fixture = Directory.CreateTempSubdirectory("hp-lsp-import-");
		try
		{
			var src = fixture.CreateSubdirectory("src");
			File.WriteAllText(Path.Combine(fixture.FullName, "hotpotato.toml"),
				$$"""
				[project]
				name = "editor"
				version = "0.1.0"
				sdk = "{{SdkSnapshot.Bundled.Version}}"
				type = "library"
				namespace = "Editor"
				""");
			File.WriteAllText(Path.Combine(src.FullName, "Main.hp"), "import Core.Components; public i32 F() { return 1; }");
			var path = Path.Combine(src.FullName, "Application.hp");
			var uri = new Uri(path).AbsoluteUri;
			var text = "class Application : StatelessComponent {}";
			var document = new { uri, };
			var position = new { line = 0, character = text.IndexOf("StatelessComponent", StringComparison.Ordinal) + 5, };
			using var requests = new MemoryStream();
			using var responses = new MemoryStream();
			var transport = new MessageTransport(Stream.Null, requests);
			Send(transport, new { jsonrpc = "2.0", id = 1, method = "initialize", });
			Send(transport, new
			{
				jsonrpc = "2.0",
				method = "textDocument/didOpen",
				@params = new { textDocument = new { uri, languageId = "hot-potato", version = 1, text, }, },
			});
			Send(transport, new
			{
				jsonrpc = "2.0",
				id = 2,
				method = "textDocument/codeAction",
				@params = new
				{
					textDocument = document,
					range = new { start = position, end = position, },
					context = new { diagnostics = Array.Empty<object>(), },
				},
			});
			Send(transport, new
			{
				jsonrpc = "2.0",
				id = 3,
				method = "textDocument/completion",
				@params = new { textDocument = document, position, },
			});
			Send(transport, new
			{
				jsonrpc = "2.0",
				method = "textDocument/didChange",
				@params = new
				{
					textDocument = new { uri, version = 2, },
					contentChanges = new[] { new { text = "import Core.Components;\n" + text, }, },
				},
			});
			Send(transport, new { jsonrpc = "2.0", id = 4, method = "shutdown", });
			Send(transport, new { jsonrpc = "2.0", method = "exit", });
			requests.Position = 0;
			Assert.That(new Server(requests, responses).Run(), Is.Zero);
			responses.Position = 0;
			var reader = new MessageTransport(responses, Stream.Null);
			var messages = new List<JsonElement>();
			while (reader.Read() is { } message)
				using (message)
					messages.Add(message.RootElement.Clone());

			Assert.That(messages[0].GetProperty("result").GetProperty("capabilities")
				.GetProperty("codeActionProvider").GetBoolean(), Is.True);
			var action = messages[2].GetProperty("result").EnumerateArray().Single();
			Assert.That(action.GetProperty("title").GetString(), Is.EqualTo("Import Core.Components"));
			Assert.That(action.GetProperty("edit").GetProperty("changes").GetProperty(uri)[0]
				.GetProperty("newText").GetString(), Is.EqualTo("import Core.Components;\n"));
			var completion = messages[3].GetProperty("result").EnumerateArray()
				.Single(symbol => symbol.GetProperty("label").GetString() == "StatelessComponent");
			Assert.That(completion.GetProperty("additionalTextEdits")[0].GetProperty("newText").GetString(),
				Is.EqualTo("import Core.Components;\n"));
			Assert.That(messages[4].GetProperty("params").GetProperty("diagnostics").GetArrayLength(), Is.Zero);
			Assert.That(File.Exists(path), Is.False);
		}
		finally
		{
			fixture.Delete(recursive: true);
		}
	}

	[Test]
	public void TypedRpcResponsesPreserveIdsNullResultsAndExclusiveErrorPayloads()
	{
		using var requests = new MemoryStream();
		using var responses = new MemoryStream();
		var transport = new MessageTransport(Stream.Null, requests);
		Send(transport, new { jsonrpc = "2.0", id = "uninitialized", method = "not-a-method", });
		Send(transport, new { jsonrpc = "2.0", id = "initialization", method = "initialize", });
		Send(transport, new
		{
			jsonrpc = "2.0",
			id = "missing-position",
			method = "textDocument/completion",
			@params = new { textDocument = new { uri = "file:///test.hp", }, },
		});
		Send(transport, new { jsonrpc = "2.0", id = "shutdown", method = "shutdown", });
		Send(transport, new { jsonrpc = "2.0", method = "exit", });
		requests.Position = 0;
		Assert.That(new Server(requests, responses).Run(), Is.Zero);
		responses.Position = 0;
		var reader = new MessageTransport(responses, Stream.Null);
		var messages = new Dictionary<string, JsonElement>();
		while (reader.Read() is { } message)
			using (message)
				messages.Add(message.RootElement.GetProperty("id").GetString()!, message.RootElement.Clone());

		Assert.That(messages["uninitialized"].GetProperty("error").GetProperty("code").GetInt32(),
			Is.EqualTo(LspProtocol.ServerNotInitialized));
		Assert.That(messages["uninitialized"].TryGetProperty("result", out _), Is.False);
		Assert.That(messages["initialization"].TryGetProperty("error", out _), Is.False);
		Assert.That(messages["missing-position"].GetProperty("error").GetProperty("code").GetInt32(),
			Is.EqualTo(LspProtocol.InvalidParams));
		Assert.That(messages["shutdown"].GetProperty("result").ValueKind, Is.EqualTo(JsonValueKind.Null));
		Assert.That(messages["shutdown"].GetProperty("jsonrpc").GetString(), Is.EqualTo(LspProtocol.JsonRpcVersion));
	}

	[Test]
	public void RenameAndReferencesUseUnsavedCrossFileProjectSnapshot()
	{
		var fixture = Directory.CreateTempSubdirectory("hp-lsp-");
		try
		{
			var src = fixture.CreateSubdirectory("src");
			File.WriteAllText(Path.Combine(fixture.FullName, "hotpotato.toml"),
				$$"""
				[project]
				name = "editor"
				version = "0.1.0"
				sdk = "{{SdkSnapshot.Bundled.Version}}"
				type = "library"
				namespace = "Editor"
				""");
			var declarationPath = Path.Combine(src.FullName, "Declaration.hp");
			var declarationUri = new Uri(declarationPath).AbsoluteUri;
			File.WriteAllText(declarationPath, "public i32 Compute() { return 1; }");
			var path = Path.Combine(src.FullName, "Main.hp");
			var uri = new Uri(path).AbsoluteUri;
			const string text = "public i32 Answer() { return Compute(); }";
			using var requests = new MemoryStream();
			using var responses = new MemoryStream();
			var transport = new MessageTransport(Stream.Null, requests);
			Send(transport, new { jsonrpc = "2.0", id = 1, method = "initialize", });
			Send(transport, new
			{
				jsonrpc = "2.0",
				method = "textDocument/didOpen",
				@params = new { textDocument = new { uri, languageId = "hot-potato", version = 1, text, }, },
			});
			var position = new { line = 0, character = text.IndexOf("Compute", StringComparison.Ordinal) + 1, };
			var textDocument = new { uri, };
			Send(transport, new
			{
				jsonrpc = "2.0",
				id = 2,
				method = "textDocument/references",
				@params = new { textDocument, position, context = new { includeDeclaration = true, }, },
			});
			Send(transport, new
			{
				jsonrpc = "2.0",
				id = 3,
				method = "textDocument/rename",
				@params = new { textDocument, position, newName = "Calculate", },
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
						messages.Add(id.GetInt32(), message.RootElement.Clone());

			var capabilities = messages[1].GetProperty("result").GetProperty("capabilities");
			Assert.That(capabilities.GetProperty("referencesProvider").GetBoolean(), Is.True);
			Assert.That(capabilities.GetProperty("renameProvider").GetBoolean(), Is.True);
			var references = messages[2].GetProperty("result").EnumerateArray().ToArray();
			Assert.That(references.Select(reference => reference.GetProperty("uri").GetString()),
				Is.EquivalentTo(new[] { uri, declarationUri, }));
			var changes = messages[3].GetProperty("result").GetProperty("changes");
			Assert.That(changes.GetProperty(uri)[0].GetProperty("newText").GetString(), Is.EqualTo("Calculate"));
			Assert.That(changes.GetProperty(declarationUri)[0].GetProperty("newText").GetString(),
				Is.EqualTo("Calculate"));
			Assert.That(File.Exists(path), Is.False);
			Assert.That(File.ReadAllText(declarationPath), Does.Contain("Compute"));
		}
		finally
		{
			fixture.Delete(recursive: true);
		}
	}

	private static void Send<T>(MessageTransport transport, T message) =>
		transport.Send(JsonSerializer.SerializeToUtf8Bytes(message));
}
