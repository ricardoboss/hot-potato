using HotPotato.Compiler.Semantics;
using HotPotato.Syntax;

namespace HotPotato.Compiler;

public sealed partial class CompilerService
{
	public IReadOnlyList<SourceSpan> InferredMutableBorrows(IReadOnlyList<ProjectSource> sources, string path)
	{
		var units = ReadEditorUnits(sources, new());
		var declarations = CollectDeclarations(units, [], editorAnalysis: true);
		List<SourceSpan> hints = [];
		foreach (var function in declarations.Functions.Values
			         .Where(function => function.Declaration.Span.Path == path))
			_ = new FunctionLowerer(function, declarations, [], hints).Lower();

		return [.. hints.Distinct().OrderBy(span => span.Start)];
	}
}
