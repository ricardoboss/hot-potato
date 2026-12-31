using HotPotato.Cli.LanguageServer.Protocol;

namespace HotPotato.Cli.LanguageServer;

internal sealed partial class Server
{
	private LspInlayHint[] InlayHints(LspInlayHintParams parameters)
	{
		if (workspace.Find(parameters.TextDocument.Uri) is not { } document)
			return [];

		var start = Offset(document, parameters.Range.Start);
		var end = Offset(document, parameters.Range.End);

		return
		[
			.. workspace.InferredMutableBorrows(document)
				.Where(span => span.Start >= start && span.Start < end)
				.Select(span => new LspInlayHint(Position(span), "borrow mutable", PaddingRight: true)),
		];
	}
}
