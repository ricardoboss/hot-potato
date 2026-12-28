using HotPotato.Compiler.Types;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed record GlobalSymbol(
	string Name,
	PrimitiveType Type,
	AstNode Declaration,
	AstNode Initializer,
	SourceScope? Scope = null);
