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
			.. workspace.FunctionEffects(document)
				.Where(effect => effect.Span.Path == document.Path && effect.MayBlock && !effect.ExplicitMayBlock &&
				                 effect.Span.Start >= start && effect.Span.Start < end)
				.Select(effect => new LspInlayHint(Position(effect.Span), "[MayBlock]", null, PaddingRight: true)),
		];
	}
}
