using HotPotato.Compiler.Semantics;

namespace HotPotato.Compiler;

public sealed partial class CompilerService
{
	public IReadOnlyList<EditorBorrowHint> InferredBorrows(IReadOnlyList<ProjectSource> sources, string path)
	{
		var units = ReadEditorUnits(sources, new());
		var declarations = CollectDeclarations(units, [], editorAnalysis: true);
		List<EditorBorrowHint> hints = [];
		foreach (var function in declarations.Functions.Values
			         .Where(function => function.Declaration.Span.Path == path))
			_ = new FunctionLowerer(function, declarations, [], hints).Lower();

		return [.. hints.Distinct().OrderBy(hint => hint.Span.Start)];
	}
}
