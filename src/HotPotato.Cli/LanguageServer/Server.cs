using System.Text.Json;
using HotPotato.Compiler;
using HotPotato.Syntax;

namespace HotPotato.Cli.LanguageServer;

internal sealed class Server(Stream input, Stream output)
{
	private readonly MessageTransport transport = new(input, output);
	private readonly EditorWorkspace workspace = new();
	private bool initialized;
	private bool shutdown;

	public int Run()
	{
		while (true)
		{
			using var message = transport.Read();

			if (message is null)
				return 0;

			var root = message.RootElement;

			if (!root.TryGetProperty("method", out var method))
				continue;

			var id = root.TryGetProperty("id", out var requestId) ? requestId : default;
			var parameters = root.TryGetProperty("params", out var value) ? value : default;

			try
			{
				switch (method.GetString())
				{
					case "initialize":
						Initialize(id);

						break;
					case "initialized":
						break;
					case "shutdown":
						shutdown = true;
						Respond(id, json => json.WriteNullValue());

						break;
					case "exit":
						return shutdown ? 0 : 1;
					case "textDocument/didOpen" when initialized && !shutdown:
						var opened = parameters.GetProperty("textDocument");
						workspace.Open(Uri(opened),
							opened.GetProperty("text").GetString()!,
							opened.GetProperty("version").GetInt32());
						PublishAll();

						break;
					case "textDocument/didChange" when initialized && !shutdown:
						var changed = parameters.GetProperty("textDocument");
						foreach (var change in parameters.GetProperty("contentChanges").EnumerateArray())
							workspace.Change(Uri(changed),
								change.GetProperty("text").GetString()!,
								changed.GetProperty("version").GetInt32());
						PublishAll();

						break;
					case "textDocument/didSave" or "workspace/didChangeWatchedFiles" when initialized && !shutdown:
						PublishAll();

						break;
					case "textDocument/didClose" when initialized && !shutdown:
						var closed = Uri(parameters.GetProperty("textDocument"));
						workspace.Close(closed);
						Publish(closed, null, []);
						PublishAll();

						break;
					case "textDocument/completion" when initialized && !shutdown:
						Completion(id, parameters);

						break;
					default:
						Error(id, initialized ? -32601 : -32002, "Method not supported.");

						break;
				}
			}
			catch (Exception exception) when (exception is ArgumentException or InvalidOperationException
				                                  or KeyNotFoundException or JsonException)
			{
				Error(id, -32602, exception.Message);
			}
		}
	}

	private void Initialize(JsonElement id)
	{
		initialized = true;
		Respond(id,
			json =>
			{
				json.WriteStartObject();
				json.WriteStartObject("capabilities");
				json.WriteString("positionEncoding", "utf-16");
				json.WriteStartObject("textDocumentSync");
				json.WriteBoolean("openClose", true);
				json.WriteNumber("change", 1);
				json.WriteBoolean("save", true);
				json.WriteEndObject();
				json.WriteStartObject("completionProvider");
				json.WriteStartArray("triggerCharacters");
				json.WriteStringValue(".");
				json.WriteEndArray();
				json.WriteEndObject();
				json.WriteEndObject();
				json.WriteStartObject("serverInfo");
				json.WriteString("name", "Hot Potato");
				json.WriteEndObject();
				json.WriteEndObject();
			});
	}

	private void Completion(JsonElement id, JsonElement parameters)
	{
		var document = workspace.Find(Uri(parameters.GetProperty("textDocument")));
		IReadOnlyList<CompletionSymbol> symbols = [];

		if (document is not null)
		{
			var position = parameters.GetProperty("position");
			var offset = document.Source.SpanAt(position.GetProperty("line").GetInt32() + 1,
					position.GetProperty("character").GetInt32() + 1,
					0)
				.Start;
			symbols = workspace.Complete(document, offset);
		}

		Respond(id,
			json =>
			{
				json.WriteStartArray();

				foreach (var symbol in symbols)
				{
					json.WriteStartObject();
					json.WriteString("label", symbol.Name);
					json.WriteNumber("kind",
						symbol.Kind switch
						{
							CompletionKind.Type => 7,
							CompletionKind.Function => 3,
							CompletionKind.Variable => 6,
							CompletionKind.Field => 5,
							CompletionKind.Property => 10,
							CompletionKind.Constant => 21,
							CompletionKind.EnumMember => 20,
							_ => 1,
						});
					if (symbol.Detail is not null)
						json.WriteString("detail", symbol.Detail);

					json.WriteEndObject();
				}

				json.WriteEndArray();
			});
	}

	private void PublishAll()
	{
		foreach (var (document, diagnostics) in workspace.Diagnostics())
			Publish(document.Uri, document, diagnostics);
	}

	private void Publish(string uri, OpenDocument? document, IReadOnlyList<SyntaxDiagnostic> diagnostics)
	{
		transport.Send(json =>
		{
			json.WriteStartObject();
			json.WriteString("jsonrpc", "2.0");
			json.WriteString("method", "textDocument/publishDiagnostics");
			json.WriteStartObject("params");
			json.WriteString("uri", uri);
			if (document is not null)
				json.WriteNumber("version", document.Version);

			json.WriteStartArray("diagnostics");

			foreach (var diagnostic in diagnostics)
			{
				json.WriteStartObject();
				json.WriteStartObject("range");
				Position(json, "start", diagnostic.Span);
				Position(json, "end", document!.Source.Span(diagnostic.Span.Start + diagnostic.Span.Length, 0));
				json.WriteEndObject();
				json.WriteNumber("severity", diagnostic.IsWarning ? 2 : 1);
				json.WriteString("code", diagnostic.Code);
				json.WriteString("message", diagnostic.Message);
				json.WriteString("source", "Hot Potato");
				json.WriteEndObject();
			}

			json.WriteEndArray();
			json.WriteEndObject();
			json.WriteEndObject();
		});
	}

	private static void Position(Utf8JsonWriter json, string name, SourceSpan span)
	{
		json.WriteStartObject(name);
		json.WriteNumber("line", Math.Max(0, span.Line - 1));
		json.WriteNumber("character", Math.Max(0, span.Column - 1));
		json.WriteEndObject();
	}

	private static string Uri(JsonElement document) => document.GetProperty("uri").GetString()!;

	private void Respond(JsonElement id, Action<Utf8JsonWriter> result) =>
		Reply(id,
			json =>
			{
				json.WritePropertyName("result");
				result(json);
			});

	private void Error(JsonElement id, int code, string message) =>
		Reply(id,
			json =>
			{
				json.WriteStartObject("error");
				json.WriteNumber("code", code);
				json.WriteString("message", message);
				json.WriteEndObject();
			});

	private void Reply(JsonElement id, Action<Utf8JsonWriter> write)
	{
		if (id.ValueKind == JsonValueKind.Undefined)
			return;

		transport.Send(json =>
		{
			json.WriteStartObject();
			json.WriteString("jsonrpc", "2.0");
			json.WritePropertyName("id");
			id.WriteTo(json);
			write(json);
			json.WriteEndObject();
		});
	}
}
