using HotPotato.Cli.LanguageServer.Protocol;
using HotPotato.Compiler;
using HotPotato.Syntax.Ast;

namespace HotPotato.Cli.LanguageServer;

internal sealed partial class Server
{
	private LspDocumentSymbol[] DocumentSymbols(LspDocumentSymbolParams parameters)
	{
		if (workspace.Find(parameters.TextDocument.Uri) is not { } document)
			return [];

		var source = document.Source;

		return [.. CompilerService.DocumentSymbols(document.Text, document.Path).Select(symbol => Convert(symbol))];

		LspDocumentSymbol Convert(EditorDocumentSymbol symbol, bool member = false) => new(
			symbol.Name,
			symbol.Kind switch
			{
				AstKind.Class => LspProtocol.SymbolClass,
				AstKind.Struct => LspProtocol.SymbolStruct,
				AstKind.Enum => LspProtocol.SymbolEnum,
				AstKind.Interface => LspProtocol.SymbolInterface,
				AstKind.Case => LspProtocol.SymbolEnumMember,
				AstKind.Function => member ? LspProtocol.SymbolMethod : LspProtocol.SymbolFunction,
				AstKind.Constructor => LspProtocol.SymbolConstructor,
				AstKind.Property => LspProtocol.SymbolProperty,
				AstKind.Field => LspProtocol.SymbolField,
				AstKind.Event => LspProtocol.SymbolEvent,
				AstKind.Constant => LspProtocol.SymbolConstant,
				_ => throw new InvalidOperationException("Unsupported document symbol."),
			},
			Range(source, symbol.Span),
			Range(source, symbol.Selection),
			[.. symbol.Children.Select(child => Convert(child, member: true))]);
	}
}
