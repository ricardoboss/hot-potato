using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed record StructDefinition(string Name, AstNode Declaration, SourceScope? Scope);
