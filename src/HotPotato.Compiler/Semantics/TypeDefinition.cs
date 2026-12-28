using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed record TypeDefinition(string Name, AstNode Declaration, SourceScope? Scope);
