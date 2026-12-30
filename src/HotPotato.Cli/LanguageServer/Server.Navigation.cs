using System.Text.Json;
using HotPotato.Compiler;
using HotPotato.Syntax;
using HotPotato.Tooling;

namespace HotPotato.Cli.LanguageServer;

internal sealed partial class Server
{
	private void Definition(JsonElement id, JsonElement parameters)
	{
		var document = workspace.Find(Uri(parameters.GetProperty("textDocument")));
		EditorDefinition? definition = null;
		if (document is not null)
		{
			var offset = Offset(document, parameters.GetProperty("position"));
			definition = workspace.Inspect(document, offset).SingleOrDefault()?.Definition;
			if (definition is null)
			{
				foreach (var entry in workspace.Documentation(document))
				{
					if (offset < entry.Comment.Start || offset > entry.Comment.Start + entry.Comment.Length)
						continue;

					foreach (var (name, span) in entry.References)
					{
						if (span is not { } location)
							continue;

						var reference = "[" + name + "]";
						var position = document.Text.IndexOf(reference, entry.Comment.Start, entry.Comment.Length,
							StringComparison.Ordinal);
						while (position >= 0 && position + reference.Length <= entry.Comment.Start + entry.Comment.Length)
						{
							if (offset >= position && offset <= position + reference.Length)
							{
								definition = workspace.ResolveDefinition(document, location).SingleOrDefault();

								break;
							}

							position = document.Text.IndexOf(reference, position + reference.Length,
								StringComparison.Ordinal);
						}

						if (definition is not null)
							break;
					}
				}
			}
		}

		Respond(id, json =>
		{
			if (definition is null)
			{
				json.WriteNullValue();

				return;
			}

			var location = definition.IsSdk
				? stubs.Open(definition)
				: (Path: definition.Source.Path!, Span: definition.Span);
			var uri = new Uri(Path.GetFullPath(location.Path)).AbsoluteUri;
			var source = definition.IsSdk ? new SourceText(File.ReadAllText(location.Path), location.Path) : definition.Source;
			json.WriteStartObject();
			json.WriteString("uri", uri);
			json.WriteStartObject("range");
			Position(json, "start", location.Span);
			Position(json, "end", source.Span(location.Span.Start + location.Span.Length, 0));
			json.WriteEndObject();
			json.WriteEndObject();
		});
	}

	private void Hover(JsonElement id, JsonElement parameters)
	{
		var document = workspace.Find(Uri(parameters.GetProperty("textDocument")));
		var definition = document is null ? null : workspace.Inspect(document, Offset(document,
			parameters.GetProperty("position"))).SingleOrDefault()?.Definition;
		Respond(id, json =>
		{
			if (document is null || definition is null)
			{
				json.WriteNullValue();

				return;
			}

			var markdown = RenderDocumentation(document, definition);
			json.WriteStartObject();
			WriteMarkdown(json, "contents", "```hotpotato\n" + definition.Signature + "\n```\n\n" + markdown);
			json.WriteEndObject();
		});
	}

	private void SignatureHelp(JsonElement id, JsonElement parameters)
	{
		var document = workspace.Find(Uri(parameters.GetProperty("textDocument")));
		var signatures = document is null ? [] : workspace.Signatures(document, Offset(document,
			parameters.GetProperty("position")));
		Respond(id, json =>
		{
			if (document is null || signatures.Count == 0)
			{
				json.WriteNullValue();

				return;
			}

			json.WriteStartObject();
			json.WriteStartArray("signatures");
			foreach (var signature in signatures)
			{
				json.WriteStartObject();
				json.WriteString("label", signature.Label);
				if (signature.Definition is { } definition && definition.Markdown.Length > 0)
					WriteMarkdown(json, "documentation", RenderDocumentation(document, definition));

				var markdown = new DocumentationMarkdown(signature.Definition?.Markdown ?? "");
				json.WriteStartArray("parameters");
				foreach (var parameter in signature.Parameters)
				{
					json.WriteStartObject();
					json.WriteString("label", parameter.Label);
					var description = markdown.ForParameter(parameter.Name, name => $"`{name}`");
					if (description.Length > 0)
						WriteMarkdown(json, "documentation", description);

					json.WriteEndObject();
				}

				json.WriteEndArray();
				if (signature.ActiveParameter is { } active)
					json.WriteNumber("activeParameter", active);

				json.WriteEndObject();
			}

			json.WriteEndArray();
			json.WriteNumber("activeSignature", LspProtocol.DefaultActiveSignature);
			if (signatures[0].ActiveParameter is { } selected)
				json.WriteNumber("activeParameter", selected);

			json.WriteEndObject();
		});
	}

	private string RenderDocumentation(OpenDocument document, EditorDefinition definition)
	{
		var markdown = new DocumentationMarkdown(definition.Markdown);
		if (markdown.References.Count == 0)
			return definition.Markdown;

		var refs = workspace.Documentation(document, definition.Source.Path)
			.FirstOrDefault(entry => entry.Declaration.Span.Start == definition.Span.Start).References;
		return markdown.Render(name =>
		{
			if (refs?.GetValueOrDefault(name) is not { } location)
				return $"`{name}`";

			if (location.Path is { } path && Path.IsPathRooted(path))
				return $"[`{name}`]({new Uri(path).AbsoluteUri}#L{location.Line})";

			if (workspace.ResolveDefinition(document, location) is
			    [{ IsSdk: true, Declaration.Kind: not (HotPotato.Syntax.Ast.AstKind.Parameter or HotPotato.Syntax.Ast.AstKind.GenericParameter), } sdk])
			{
				var stub = stubs.Open(sdk);
				return $"[`{name}`]({new Uri(stub.Path).AbsoluteUri}#L{stub.Span.Line})";
			}

			return $"`{name}`";
		});
	}

	private static void WriteMarkdown(Utf8JsonWriter json, string property, string markdown)
	{
		json.WriteStartObject(property);
		json.WriteString("kind", "markdown");
		json.WriteString("value", markdown);
		json.WriteEndObject();
	}
}
