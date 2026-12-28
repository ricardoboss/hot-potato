namespace HotPotato.Compiler.Semantics;

internal sealed record ClassBaseReference(TypeDefinition Definition, IReadOnlyList<ClassArgument> Arguments);
