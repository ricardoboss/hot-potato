namespace HotPotato.Syntax.Ast;

/// <summary>A syntax-only abstract node, with punctuation and grammar scaffolding removed.</summary>
public sealed record AstNode(string Kind, SourceSpan Span, string? Value, IReadOnlyList<AstNode> Children);
