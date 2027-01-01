using HotPotato.Syntax;

namespace HotPotato.Compiler;

public sealed record EditorGenericHint(SourceSpan Callee, string Label);
