namespace HotPotato.Syntax;

public sealed record SyntaxToken(string Kind, string Text, SourceSpan Span, bool IsTrivia);
