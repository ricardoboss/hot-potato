using HotPotato.Compiler.Ir;
using HotPotato.Syntax;

namespace HotPotato.Compiler;

public sealed record CompilationResult(
	SourceText Source,
	IrProgram? Program,
	IReadOnlyList<SyntaxDiagnostic> Diagnostics)
{
	public IReadOnlyList<EditorFunctionEffect> Effects { get; init; } = [];

	public bool Succeeded => Program is not null && Diagnostics.All(diagnostic => diagnostic.IsWarning);
}
