using Antlr4.Runtime;
using Antlr4.Runtime.Tree;

namespace HotPotato.Syntax;

internal sealed class SyntaxTreeBuilder(SourceText source, Parser parser)
{
    private readonly SyntaxTokenFactory tokens = new(source, parser.Vocabulary);

    public SyntaxNode Build(IParseTree tree)
    {
        if (tree is ITerminalNode terminal)
        {
            var token = tokens.Create(terminal.Symbol);
            return new SyntaxNode(token.Kind, token.Span, [], token, tree is IErrorNode);
        }

        var rule = (ParserRuleContext)tree;
        var children = Enumerable.Range(0, tree.ChildCount).Select(index => Build(tree.GetChild(index))).ToArray();
        var start = Math.Max(0, rule.Start?.StartIndex ?? 0);
        var end = rule.Stop is { StopIndex: >= 0 } stop ? stop.StopIndex + 1 : start;
        return new SyntaxNode(parser.RuleNames[rule.RuleIndex], source.Span(start, Math.Max(0, end - start)), children);
    }
}
