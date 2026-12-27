namespace HotPotato.Syntax;

/// <summary>A grammar-level syntax tree, independent of ANTLR's generated types.
/// Semantic AST lowering is a later compiler stage.</summary>
public sealed record SyntaxNode(string Kind, SourceSpan Span, IReadOnlyList<SyntaxNode> Children, SyntaxToken? Token = null, bool IsError = false);
