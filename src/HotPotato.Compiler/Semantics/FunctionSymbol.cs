using HotPotato.Compiler.Types;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed record ParameterSymbol(string Name, PrimitiveType Type, AstNode Declaration);
internal sealed record FunctionSymbol(string Name, PrimitiveType ReturnType, IReadOnlyList<ParameterSymbol> Parameters, AstNode Declaration, AstNode Body);
internal sealed record GlobalSymbol(string Name, PrimitiveType Type, AstNode Declaration, AstNode Initializer);
