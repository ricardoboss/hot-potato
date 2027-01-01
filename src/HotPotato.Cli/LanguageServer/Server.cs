using System.Diagnostics;
using System.Text.Json;
using HotPotato.Cli.LanguageServer.Protocol;
using HotPotato.Compiler;
using HotPotato.Syntax;
using HotPotato.Tooling;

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
			var message = transport.Read(LspJsonContext.Type<RpcRequest>());
			if (message is null)
				return 0;

			if (message.Method is null)
				continue;

			var id = message.Id;
			try
			{
				Debug.Assert(message.Method is not null);

				switch (message.Method)
				{
					case "initialize":
						Initialize(id);

						break;
					case "initialized":
						break;
					case "shutdown":
						shutdown = true;
						Respond<string?>(id, null);

						break;
					case "exit":
						return shutdown ? 0 : 1;
					case "textDocument/didOpen" when initialized && !shutdown:
						var opened = Params<LspDidOpenParams>(message).TextDocument;
						workspace.Open(opened.Uri, opened.Text, opened.Version);
						PublishAll();

						break;
					case "textDocument/didChange" when initialized && !shutdown:
						var changed = Params<LspDidChangeParams>(message);
						foreach (var change in changed.ContentChanges)
							workspace.Change(changed.TextDocument.Uri, change.Text, changed.TextDocument.Version);

						PublishAll();

						break;
					case "textDocument/didSave" or "workspace/didChangeWatchedFiles" when initialized && !shutdown:
						PublishAll();

						break;
					case "textDocument/didClose" when initialized && !shutdown:
						var closed = Params<LspDidCloseParams>(message).TextDocument.Uri;
						workspace.Close(closed);
						Publish(closed, null, []);
						PublishAll();

						break;
					case "textDocument/completion" when initialized && !shutdown:
						Respond(id, Completion(Params<LspPositionParams>(message)));

						break;
					case "textDocument/definition" when initialized && !shutdown:
						Respond(id, Definition(Params<LspPositionParams>(message)));

						break;
					case "textDocument/references" when initialized && !shutdown:
						Respond(id, References(Params<LspReferenceParams>(message)));

						break;
					case "textDocument/rename" when initialized && !shutdown:
						Respond(id, Rename(Params<LspRenameParams>(message)));

						break;
					case "textDocument/hover" when initialized && !shutdown:
						Respond(id, Hover(Params<LspPositionParams>(message)));

						break;
					case "textDocument/signatureHelp" when initialized && !shutdown:
						Respond(id, SignatureHelp(Params<LspPositionParams>(message)));

						break;
					case "textDocument/documentSymbol" when initialized && !shutdown:
						Respond(id, DocumentSymbols(Params<LspDocumentSymbolParams>(message)));

						break;
					case "textDocument/inlayHint" when initialized && !shutdown:
						Respond(id, InlayHints(Params<LspInlayHintParams>(message)));

						break;
					case "textDocument/formatting" when initialized && !shutdown:
						Respond(id, FormatDocument(Params<LspDocumentSymbolParams>(message).TextDocument, null));

						break;
					case "textDocument/rangeFormatting" when initialized && !shutdown:
						var formatting = Params<LspRangeFormattingParams>(message);
						Respond(id, FormatDocument(formatting.TextDocument, formatting.Range));

						break;
					case "textDocument/codeAction" when initialized && !shutdown:
						Respond(id, CodeActions(Params<LspCodeActionParams>(message)));

						break;
					default:
						Error(id, initialized ? LspProtocol.MethodNotFound : LspProtocol.ServerNotInitialized,
							"Method not supported.");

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

	private static T Params<T>(RpcRequest request) =>
		request.Params.Deserialize(LspJsonContext.Type<T>()) ??
		throw new JsonException($"Missing parameters for {request.Method}.");

	private void Initialize(JsonElement id)
	{
		initialized = true;
		Respond(id, new LspInitializeResult(new(
				PositionEncoding: "utf-16",
				TextDocumentSync: new(OpenClose: true, Change: LspProtocol.SyncFull, Save: true),
				CodeActionProvider: true,
				DefinitionProvider: true,
				ReferencesProvider: true,
				RenameProvider: true,
				HoverProvider: true,
				InlayHintProvider: true,
				DocumentSymbolProvider: true,
				DocumentFormattingProvider: true,
				DocumentRangeFormattingProvider: true,
				SignatureHelpProvider: new(["(", ",", ":"]),
				CompletionProvider: new(["."])),
			new("Hot Potato")));
	}

	private LspCompletionItem[] Completion(LspPositionParams parameters)
	{
		if (workspace.Find(parameters.TextDocument.Uri) is not { } document)
			return [];

		var offset = Offset(document, parameters.Position);
		return [.. workspace.Complete(document, offset).Select(symbol => CompletionItem(document, offset, symbol))];
	}

	private static LspCompletionItem CompletionItem(OpenDocument document, int offset, CompletionSymbol symbol)
	{
		var kind = symbol.Kind switch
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
		};
		var documentation = symbol.Definition is { Markdown.Length: > 0, } definition
			? new LspMarkup(new DocumentationMarkdown(definition.Markdown).Render(name => $"`{name}`"))
			: null;
		var (edit, additionalEdits) = symbol.ImportNamespace is { } import
			? CompletionImport(document, offset, symbol.Name, import)
			: (null, null);

		return new(symbol.Name, kind, symbol.Detail, documentation, edit, additionalEdits);
	}

	private LspCodeAction[] CodeActions(LspCodeActionParams parameters)
	{
		if (workspace.Find(parameters.TextDocument.Uri) is not { } document || !AllowsQuickFix(parameters))
			return [];

		var start = Offset(document, parameters.Range.Start);
		var end = Offset(document, parameters.Range.End);
		var diagnostics = publishedDiagnostics.GetValueOrDefault(document.Uri) ?? [];
		var imports = diagnostics
			.Where(diagnostic => diagnostic is { IsWarning: false, Code: "HP2001" or "HP2004", } &&
			                     diagnostic.Span.Start <= end &&
			                     diagnostic.Span.Start + diagnostic.Span.Length >= start)
			.SelectMany(diagnostic => workspace.SuggestImports(document, diagnostic.Span))
			.Select(symbol => symbol.ImportNamespace)
			.OfType<string>()
			.Distinct(StringComparer.Ordinal);

		var borrowFixes = diagnostics
			.Where(diagnostic => diagnostic.Code == EditorDiagnosticCodes.RedundantBorrow &&
			                     diagnostic.Span.Start <= end &&
			                     diagnostic.Span.Start + diagnostic.Span.Length >= start)
			.Select(diagnostic => RemoveBorrowPrefix(document, diagnostic.Span))
			.Where(edits => edits.Length > 0)
			.Select(edits => new LspCodeAction("Remove redundant borrow", "quickfix",
				new(new() { [document.Uri] = edits, })));

		return
		[
			.. imports.Select(import => new LspCodeAction($"Import {import}", "quickfix",
				new(new() { [document.Uri] = [Edit(document, 0, 0, ImportText(document, import))], }))),
			.. borrowFixes,
		];
	}

	private static SyntaxToken[] BorrowPrefixTokens(OpenDocument document, SourceSpan span) =>
	[
		.. new HotPotatoParserService().Tokenize(document.Text.Substring(span.Start, span.Length)).Tokens
			.Where(token => !token.IsTrivia)
			.TakeWhile(token => token.Text is "borrow" or "mutable"),
	];

	private static LspTextEdit[] RemoveBorrowPrefix(OpenDocument document, SourceSpan span)
	{
		var tokens = BorrowPrefixTokens(document, span);
		if (tokens is not [{ Text: "borrow", }, ..])
			return [];

		return
		[
			.. tokens.Select(token =>
			{
				var start = span.Start + token.Span.Start;
				var end = start + token.Span.Length;
				while (end < span.Start + span.Length && document.Text[end] is ' ' or '	')
					end++;

				return Edit(document, start, end, "");
			}),
		];
	}

	private static bool AllowsQuickFix(LspCodeActionParams parameters) =>
		parameters.Context?.Only is not { } kinds || kinds.Contains("quickfix", StringComparer.Ordinal);

	private static int Offset(OpenDocument document, LspPosition position) =>
		document.Source.SpanAt(position.Line + 1, position.Character + 1, 0).Start;

	private static string ImportText(OpenDocument document, string import) =>
		$"import {import};" + (document.Text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n");

	private static (LspTextEdit? Primary, LspTextEdit[]? Additional) CompletionImport(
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

		var text = ImportText(document, import);

		return start == 0
			? (Edit(document, start, end, text + name), null)
			: (Edit(document, start, end, name), [Edit(document, 0, 0, text)]);
	}

	private static LspTextEdit Edit(OpenDocument document, int start, int end, string text) =>
		new(new(Position(document.Source.Span(start, 0)), Position(document.Source.Span(end, 0))), text);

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

		var results = diagnostics.Select(diagnostic =>
		{
			var severity = diagnostic.Code is EditorDiagnosticCodes.UnusedImport or EditorDiagnosticCodes.RedundantBorrow
				? LspProtocol.DiagnosticHint
				: diagnostic.IsWarning ? LspProtocol.DiagnosticWarning : LspProtocol.DiagnosticError;
			int[]? tags = severity == LspProtocol.DiagnosticHint ? [LspProtocol.TagUnnecessary] : null;
			var span = diagnostic.Span;
			if (diagnostic.Code == EditorDiagnosticCodes.RedundantBorrow &&
			    BorrowPrefixTokens(document!, span) is [.., var last])
				span = span with { Length = last.Span.Start + last.Span.Length, };

			return new LspDiagnostic(Range(document!.Source, span), severity, diagnostic.Code,
				diagnostic.Message, tags);
		}).ToArray();
		var message = new RpcNotification<LspPublishDiagnosticsParams>("textDocument/publishDiagnostics",
			new(uri, document?.Version, results));
		transport.Send(message, LspJsonContext.Type<RpcNotification<LspPublishDiagnosticsParams>>());
	}

	private static LspPosition Position(SourceSpan span) =>
		new(Math.Max(0, span.Line - 1), Math.Max(0, span.Column - 1));

	private static LspRange Range(SourceText source, SourceSpan span) =>
		new(Position(span), Position(source.Span(span.Start + span.Length, 0)));

	private void Respond<T>(JsonElement id, T result)
	{
		if (id.ValueKind != JsonValueKind.Undefined)
			transport.Send(new(id, result), LspJsonContext.Type<RpcResponse<T>>());
	}

	private void Error(JsonElement id, int code, string message)
	{
		if (id.ValueKind != JsonValueKind.Undefined)
			transport.Send(new(id, new(code, message)), LspJsonContext.Type<RpcErrorResponse>());
	}
}
