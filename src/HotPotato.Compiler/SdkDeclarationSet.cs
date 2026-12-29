using HotPotato.Syntax;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler;

internal sealed record SdkDeclarationSet(
	IReadOnlyList<(AstNode Ast, ProjectSource Project)> Units,
	IReadOnlyList<SyntaxDiagnostic> Diagnostics);
