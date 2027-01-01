using HotPotato.Syntax;

namespace HotPotato.Compiler;

public sealed record EditorInlayHint(SourceSpan Span, string Label, bool ParameterHint, bool PaddingRight);
