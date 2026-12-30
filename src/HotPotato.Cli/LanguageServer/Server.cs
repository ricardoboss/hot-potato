using System.Text.Json;
using HotPotato.Compiler;
using HotPotato.Syntax;

namespace HotPotato.Cli.LanguageServer;

internal sealed partial class Server(Stream input, Stream output, string? stubCache = null)
{
	private readonly MessageTransport transport = new(input, output);
	private readonly EditorWorkspace workspace = new(new(stubCache));
	private readonly SdkStub stubs = new(stubCache);
	private readonly Dictionary<string, IReadOnlyList<SyntaxDiagnostic>> publishedDiagnostics = new(StringComparer.Ordinal);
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
					case "textDocument/definition" when initialized && !shutdown:
						Definition(id, parameters);

						break;
					case "textDocument/hover" when initialized && !shutdown:
						Hover(id, parameters);

						break;
					case "textDocument/signatureHelp" when initialized && !shutdown:
						SignatureHelp(id, parameters);

						break;
					case "textDocument/codeAction" when initialized && !shutdown:
						CodeActions(id, parameters);

						break;
					default:
						Error(id, initialized ? LspProtocol.MethodNotFound : LspProtocol.ServerNotInitialized, "Method not supported.");

						break;
				}
			}
			catch (Exception exception) when (exception is ArgumentException or InvalidOperationException
				                                  or KeyNotFoundException or JsonException)
			{
				Error(id, LspProtocol.InvalidParams, exception.Message);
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
				json.WriteNumber("change", LspProtocol.SyncFull);
				json.WriteBoolean("save", true);
				json.WriteEndObject();
				json.WriteBoolean("codeActionProvider", true);
				json.WriteBoolean("definitionProvider", true);
				json.WriteBoolean("hoverProvider", true);
				json.WriteStartObject("signatureHelpProvider");
				json.WriteStartArray("triggerCharacters");
				json.WriteStringValue("(");
				json.WriteStringValue(",");
				json.WriteStringValue(":");
				json.WriteEndArray();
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
		var offset = 0;

		if (document is not null)
		{
			var position = parameters.GetProperty("position");
			offset = document.Source.SpanAt(position.GetProperty("line").GetInt32() + 1,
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
							CompletionKind.Type => LspProtocol.CompletionClass,
							CompletionKind.Function => LspProtocol.CompletionFunction,
							CompletionKind.Variable => LspProtocol.CompletionVariable,
							CompletionKind.Field => LspProtocol.CompletionField,
							CompletionKind.Property => LspProtocol.CompletionProperty,
							CompletionKind.Constant => LspProtocol.CompletionConstant,
							CompletionKind.EnumMember => LspProtocol.CompletionEnumMember,
							CompletionKind.Namespace => LspProtocol.CompletionModule,
							_ => LspProtocol.CompletionText,
						});
					if (symbol.Detail is not null)
						json.WriteString("detail", symbol.Detail);

					if (symbol.Definition is { Markdown.Length: > 0, } definition)
						WriteMarkdown(json, "documentation", new HotPotato.Tooling.DocumentationMarkdown(definition.Markdown)
							.Render(name => $"`{name}`"));

					if (symbol.ImportNamespace is { } import && document is not null)
						WriteCompletionImport(json, document, offset, symbol.Name, import);

					json.WriteEndObject();
				}

				json.WriteEndArray();
			});
	}

	private void CodeActions(JsonElement id, JsonElement parameters)
	{
		var document = workspace.Find(Uri(parameters.GetProperty("textDocument")));
		Respond(id, json =>
		{
			json.WriteStartArray();

			if (document is not null && AllowsQuickFix(parameters))
			{
				var range = parameters.GetProperty("range");
				var start = Offset(document, range.GetProperty("start"));
				var end = Offset(document, range.GetProperty("end"));
				var diagnostics = publishedDiagnostics.GetValueOrDefault(document.Uri) ?? [];
				var imports = diagnostics
					.Where(diagnostic => !diagnostic.IsWarning &&
					                     diagnostic.Code is "HP2001" or "HP2004" &&
					                     diagnostic.Span.Start <= end &&
					                     diagnostic.Span.Start + diagnostic.Span.Length >= start)
					.SelectMany(diagnostic => workspace.SuggestImports(document, diagnostic.Span))
					.Select(symbol => symbol.ImportNamespace)
					.OfType<string>()
					.Distinct(StringComparer.Ordinal);

				foreach (var import in imports)
				{
					json.WriteStartObject();
					json.WriteString("title", $"Import {import}");
					json.WriteString("kind", "quickfix");
					json.WriteStartObject("edit");
					json.WriteStartObject("changes");
					json.WriteStartArray(document.Uri);
					WriteEdit(json, document, 0, 0, ImportText(document, import));
					json.WriteEndArray();
					json.WriteEndObject();
					json.WriteEndObject();
					json.WriteEndObject();
				}
			}

			json.WriteEndArray();
		});
	}

	private static bool AllowsQuickFix(JsonElement parameters) =>
		!parameters.TryGetProperty("context", out var context) ||
		!context.TryGetProperty("only", out var kinds) ||
		kinds.EnumerateArray().Any(kind => kind.GetString() == "quickfix");

	private static int Offset(OpenDocument document, JsonElement position) =>
		document.Source.SpanAt(position.GetProperty("line").GetInt32() + 1,
			position.GetProperty("character").GetInt32() + 1, 0).Start;

	private static string ImportText(OpenDocument document, string import) =>
		$"import {import};" + (document.Text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n");

	private static void WriteCompletionImport(
		Utf8JsonWriter json,
		OpenDocument document,
		int offset,
		string name,
		string import)
	{
		var start = offset;
		while (start > 0 && (char.IsLetterOrDigit(document.Text[start - 1]) || document.Text[start - 1] == '_'))
			start--;

		var end = offset;
		while (end < document.Text.Length && (char.IsLetterOrDigit(document.Text[end]) || document.Text[end] == '_'))
			end++;

		json.WritePropertyName("textEdit");
		WriteEdit(json, document, start, end, start == 0 ? ImportText(document, import) + name : name);
		if (start == 0)
			return;

		json.WriteStartArray("additionalTextEdits");
		WriteEdit(json, document, 0, 0, ImportText(document, import));
		json.WriteEndArray();
	}

	private static void WriteEdit(Utf8JsonWriter json, OpenDocument document, int start, int end, string text)
	{
		json.WriteStartObject();
		json.WriteStartObject("range");
		Position(json, "start", document.Source.Span(start, 0));
		Position(json, "end", document.Source.Span(end, 0));
		json.WriteEndObject();
		json.WriteString("newText", text);
		json.WriteEndObject();
	}

	private void PublishAll()
	{
		foreach (var (document, diagnostics) in workspace.Diagnostics())
			Publish(document.Uri, document, diagnostics);
	}

	private void Publish(string uri, OpenDocument? document, IReadOnlyList<SyntaxDiagnostic> diagnostics)
	{
		if (document is null)
			_ = publishedDiagnostics.Remove(uri);
		else
			publishedDiagnostics[uri] = diagnostics;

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
				var severity = diagnostic.Code == EditorDiagnosticCodes.UnusedImport
					? LspProtocol.DiagnosticHint
					: diagnostic.IsWarning ? LspProtocol.DiagnosticWarning : LspProtocol.DiagnosticError;
				json.WriteNumber("severity", severity);
				if (diagnostic.Code == EditorDiagnosticCodes.UnusedImport)
				{
					json.WriteStartArray("tags");
					json.WriteNumberValue(LspProtocol.TagUnnecessary);
					json.WriteEndArray();
				}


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
