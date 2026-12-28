using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed record ClassMethodContract(
	AstNode Declaration,
	string Signature,
	bool Abstract,
	bool Overrideable,
	TypeDefinition DeclaringType,
	IReadOnlyDictionary<string, ValueTypeSymbol> ValueArguments)
{
	public IReadOnlySet<string> VisibleMethods { get; init; } = new HashSet<string>(StringComparer.Ordinal);
}
