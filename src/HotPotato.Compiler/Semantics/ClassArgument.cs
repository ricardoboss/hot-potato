using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed record ClassArgument(AstNode Type, SourceScope? Scope);
