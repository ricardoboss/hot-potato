using HotPotato.Cli.LanguageServer.Protocol;
using HotPotato.Syntax;

namespace HotPotato.Cli.LanguageServer;

internal sealed record DiagnosticFix(
	string Code,
	string Title,
	string FixAllTitle,
	Func<SourceText, SourceSpan, LspTextEdit[]> Edits);
