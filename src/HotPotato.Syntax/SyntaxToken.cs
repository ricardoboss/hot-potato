using HotPotato.Grammar;

namespace HotPotato.Syntax;

public sealed record SyntaxToken(SyntaxTokenKind Kind, string Text, SourceSpan Span, bool IsTrivia);
