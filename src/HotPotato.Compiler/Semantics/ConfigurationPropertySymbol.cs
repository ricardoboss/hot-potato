using HotPotato.Compiler.Ir;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed record ConfigurationPropertySymbol(
	string Name,
	int Offset,
	ValueTypeSymbol Type,
	AstNode Declaration,
	AstNode? Initializer)
{
	public IrField Field(int word) => new(Offset + word, Name, Type.Layout[word]);
}
