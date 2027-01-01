using HotPotato.Cli.LanguageServer.Protocol;
using HotPotato.Syntax;
using HotPotato.Tooling.Formatting;

namespace HotPotato.Cli.LanguageServer;

internal sealed partial class Server
{
	private LspTextEdit[] FormatDocument(LspDocumentIdentifier identifier, LspRange? range)
	{
		if (workspace.Find(identifier.Uri) is not { } document ||
		    SourceFormatter.Format(new HotPotatoParserService().Parse(document.Text)) is not { } formatted)
			return [];

		// The formatter preserves all line breaks. Format with complete syntax context,
		// then return only changed lines intersecting the requested half-open range.
		var originalLines = document.Text.Split('\n');
		var formattedLines = formatted.Split('\n');
		if (originalLines.Length != formattedLines.Length)
			return [];

		var first = range?.Start.Line ?? 0;
		var last = range is null ? originalLines.Length - 1 :
			range.End.Line - (range.End.Character == 0 ? 1 : 0);
		List<LspTextEdit> edits = [];
		for (var line = Math.Max(0, first); line <= Math.Min(last, originalLines.Length - 1); line++)
		{
			var original = originalLines[line].TrimEnd('\r');
			var replacement = formattedLines[line].TrimEnd('\r');
			if (original != replacement)
				edits.Add(new(new(new(line, 0), new(line, original.Length)), replacement));
		}

		return [.. edits];
	}
}
