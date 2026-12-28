using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed record ClassMethodContract(AstNode Declaration, string Signature, bool Abstract, bool Overrideable);
