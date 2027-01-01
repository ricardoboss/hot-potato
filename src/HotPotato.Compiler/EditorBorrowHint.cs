using HotPotato.Syntax;

namespace HotPotato.Compiler;

public sealed record EditorBorrowHint(SourceSpan Span, bool Mutable);
