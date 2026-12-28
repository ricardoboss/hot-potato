using Antlr4.Runtime;
using Antlr4.Runtime.Tree;
using HotPotato.Grammar;

namespace HotPotato.Syntax;

internal sealed class SyntaxTreeBuilder(SourceText source)
{
	private readonly SyntaxTokenFactory tokens = new(source);

	public SyntaxNode Build(IParseTree tree)
	{
		if (tree is ITerminalNode terminal)
		{
			var token = tokens.Create(terminal.Symbol);

			return new(null, token.Span, [], token, tree is IErrorNode);
		}

		var rule = (ParserRuleContext)tree;
		SyntaxNode[] children = [.. Enumerable.Range(0, tree.ChildCount).Select(index => Build(tree.GetChild(index)))];
		var start = Math.Max(0, rule.Start?.StartIndex ?? 0);
		var end = rule.Stop is { StopIndex: >= 0, } stop ? stop.StopIndex + 1 : start;

		return new((SyntaxRuleKind)rule.RuleIndex, source.Span(start, Math.Max(0, end - start)), children);
	}
}
