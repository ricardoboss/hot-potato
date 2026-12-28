namespace HotPotato.Compiler.Semantics;

internal sealed record SourceScope(ProjectSource Source, IReadOnlyList<string> Imports);
