using HotPotato.Cli.LanguageServer.Protocol;
using HotPotato.Compiler;
using HotPotato.Syntax.Ast;
using HotPotato.Tooling;

namespace HotPotato.Cli.LanguageServer;

internal sealed partial class Server
{
	private LspLocation? Definition(LspPositionParams parameters)
	{
		if (workspace.Find(parameters.TextDocument.Uri) is not { } document)
			return null;

		var offset = Offset(document, parameters.Position);
		var definition = workspace.Inspect(document, offset).SingleOrDefault()?.Definition ??
		                 DocumentationDefinition(document, offset);
		if (definition is null)
			return null;

		var location = definition.IsSdk
			? stubs.Open(definition, workspace.Sdk(document))
			: (Path: definition.Source.Path!, definition.Span);
		var uri = new Uri(Path.GetFullPath(location.Path)).AbsoluteUri;
		var source = definition.IsSdk ? new(File.ReadAllText(location.Path), location.Path) : definition.Source;

		return new(uri, Range(source, location.Span));
	}

	private EditorDefinition? DocumentationDefinition(OpenDocument document, int offset)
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
						return workspace.ResolveDefinition(document, location).SingleOrDefault();

					position = document.Text.IndexOf(reference, position + reference.Length,
						StringComparison.Ordinal);
				}
			}
		}

		return null;
	}

	private LspHover? Hover(LspPositionParams parameters)
	{
		if (workspace.Find(parameters.TextDocument.Uri) is not { } document ||
		    workspace.Inspect(document, Offset(document, parameters.Position)).SingleOrDefault()?.Definition
			    is not { } definition)
			return null;

		var markdown = RenderDocumentation(document, definition);
		var effect = workspace.FunctionEffects(document).FirstOrDefault(candidate => candidate.Span == definition.Span);
		if (effect is not null)
		{
			var guarantees = string.Join(", ", effect.Guarantees.Append(effect.MayBlock ? "MayBlock" : "NonBlocking")
				.Select(name => $"`{name}`"));
			markdown += "\n\n**Effects:** " + guarantees;
		}

		return new(new("```hp\n" + definition.Signature + "\n```\n\n" + markdown));
	}

	private LspSignatureHelp? SignatureHelp(LspPositionParams parameters)
	{
		if (workspace.Find(parameters.TextDocument.Uri) is not { } document ||
		    workspace.Signatures(document, Offset(document, parameters.Position)) is not { Count: > 0, } signatures)
			return null;

		var items = signatures.Select(signature =>
		{
			var documentation = signature.Definition is { Markdown.Length: > 0, } definition
				? new LspMarkup(RenderDocumentation(document, definition))
				: null;
			var markdown = new DocumentationMarkdown(signature.Definition?.Markdown ?? "");
			var parameterInfo = signature.Parameters.Select(parameter =>
			{
				var description = markdown.ForParameter(parameter.Name, name => $"`{name}`");

				return new LspParameterInformation(parameter.Label,
					description is { Length: > 0, } ? new(description) : null);
			}).ToArray();

			return new LspSignatureInformation(signature.Label, parameterInfo, documentation, signature.ActiveParameter);
		}).ToArray();

		return new(items, LspProtocol.DefaultActiveSignature, signatures[0].ActiveParameter);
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
			    [{ IsSdk: true, Declaration.Kind: not (AstKind.Parameter or AstKind.GenericParameter), } sdk])
			{
				var stub = stubs.Open(sdk);
				return $"[`{name}`]({new Uri(stub.Path).AbsoluteUri}#L{stub.Span.Line})";
			}

			return $"`{name}`";
		});
	}
}
