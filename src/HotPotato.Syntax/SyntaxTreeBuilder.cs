using Antlr4.Runtime;
using Antlr4.Runtime.Tree;

namespace HotPotato.Syntax;

internal sealed class SyntaxTreeBuilder(SourceText source, Parser parser)
{
    public SyntaxToken Token(IToken token)
    {
        var span = token.StartIndex < 0
            ? source.SpanAt(token.Line, token.Column + 1, 0)
            : source.Span(token.StartIndex, Math.Max(0, token.StopIndex - token.StartIndex + 1));
        var kind = token.Type == TokenConstants.EOF ? "EOF" : parser.Vocabulary.GetDisplayName(token.Type);
        return new SyntaxToken(kind, token.Text ?? "", span, token.Channel != TokenConstants.DefaultChannel);
    }

    public SyntaxNode Build(IParseTree tree)
    {
        if (tree is ITerminalNode terminal)
        {
            var token = Token(terminal.Symbol);
            return new SyntaxNode(token.Kind, token.Span, [], token, tree is IErrorNode);
        }

        var rule = (ParserRuleContext)tree;
        var children = Enumerable.Range(0, tree.ChildCount).Select(index => Build(tree.GetChild(index))).ToArray();
        var start = Math.Max(0, rule.Start?.StartIndex ?? 0);
        var end = rule.Stop is { StopIndex: >= 0 } stop ? stop.StopIndex + 1 : start;
        return new SyntaxNode(parser.RuleNames[rule.RuleIndex], source.Span(start, Math.Max(0, end - start)), children);
    }
}
