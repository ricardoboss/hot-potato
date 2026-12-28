using HotPotato.Compiler.Ir;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed record ComponentFieldSymbol(IrField Field, AstNode Declaration, AstNode? Initializer);
