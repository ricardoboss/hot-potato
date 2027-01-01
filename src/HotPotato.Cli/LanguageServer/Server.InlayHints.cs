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
			.. workspace.InferredBorrows(document)
				.Where(hint => hint.Span.Start >= start && hint.Span.Start < end)
				.Select(hint => new LspInlayHint(
					Position(hint.Span),
					hint.Mutable ? "borrow mutable" : "borrow",
					LspProtocol.InlayHintParameter,
					PaddingRight: true)),
		];
	}
}
