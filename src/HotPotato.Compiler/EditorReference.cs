using HotPotato.Syntax;

namespace HotPotato.Compiler;

public sealed record EditorReference(SourceText Source, SourceSpan Span, EditorDefinition Definition, bool IsDeclaration);
