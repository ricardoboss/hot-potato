using HotPotato.Grammar;
using HotPotato.Syntax;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler;

public sealed partial class CompilerService
{
	public static IReadOnlyList<EditorDocumentSymbol> DocumentSymbols(string text, string? path = null)
	{
		var parsed = new HotPotatoParserService().Parse(text, path);
		var ast = AstBuilder.Build(parsed) ?? AstBuilder.BuildRecovered(parsed);
		var names = parsed.Tokens.Where(token => token.Kind == SyntaxTokenKind.Identifier)
			.GroupBy(token => token.Text, StringComparer.Ordinal)
			.ToDictionary(group => group.Key, group => (IReadOnlyList<SyntaxToken>)[.. group], StringComparer.Ordinal);

		return [.. Symbols(ast.Children)];

		IEnumerable<EditorDocumentSymbol> Symbols(IEnumerable<AstNode> nodes)
		{
			foreach (var node in nodes)
			{
				if (node.Kind is AstKind.Invalid or AstKind.EnumCaseList)
				{
					foreach (var child in Symbols(node.Children))
						yield return child;

					continue;
				}

				if (node.Kind is not (AstKind.Class or AstKind.Struct or AstKind.Enum or AstKind.Interface or AstKind.Function
				    or AstKind.Constructor or AstKind.Constant or AstKind.Property or AstKind.Field or AstKind.Event
				    or AstKind.Case) ||
				    node.Value is not { Length: > 0, } name ||
				    !names.TryGetValue(name, out var matching) ||
				    SymbolNameSpan(node, matching, parsed.Source) is not { } selection)
					continue;

				IReadOnlyList<EditorDocumentSymbol> children = node.Kind is AstKind.Class or AstKind.Struct or AstKind.Enum or AstKind.Interface
					? [.. Symbols(node.Children)]
					: [];
				yield return new(name, node.Kind, node.Span, selection, children);
			}
		}
	}
}
