using HotPotato.Cli.LanguageServer.Protocol;

namespace HotPotato.Cli.LanguageServer;

internal sealed partial class Server
{
	private LspLocation[] References(LspReferenceParams parameters)
	{
		if (workspace.Find(parameters.TextDocument.Uri) is not { } document)
			return [];

		var references = workspace.References(document, Offset(document, parameters.Position),
			parameters.Context.IncludeDeclaration);

		return [.. references.Select(reference => new LspLocation(
			new Uri(Path.GetFullPath(reference.Source.Path!)).AbsoluteUri,
			Range(reference.Source, reference.Span)))];
	}

	private LspWorkspaceEdit? Rename(LspRenameParams parameters)
	{
		if (workspace.Find(parameters.TextDocument.Uri) is not { } document)
			return null;

		var references = workspace.Rename(document, Offset(document, parameters.Position), parameters.NewName);
		if (references.Count == 0)
			return null;

		var changes = references.GroupBy(reference => new Uri(Path.GetFullPath(reference.Source.Path!)).AbsoluteUri)
			.ToDictionary(group => group.Key, group => group.Select(reference =>
				new LspTextEdit(Range(reference.Source, reference.Span), parameters.NewName)).ToArray());

		return new(changes);
	}
}
