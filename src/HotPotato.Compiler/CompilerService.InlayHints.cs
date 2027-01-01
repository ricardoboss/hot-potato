using HotPotato.Compiler.Semantics;

namespace HotPotato.Compiler;

public sealed partial class CompilerService
{
	public IReadOnlyList<EditorBorrowHint> InferredBorrows(IReadOnlyList<ProjectSource> sources, string path) =>
		CollectInlayHints(sources, path).Borrows;

	public IReadOnlyList<EditorInlayHint> InlayHints(IReadOnlyList<ProjectSource> sources, string path)
	{
		var (borrows, generics) = CollectInlayHints(sources, path);
		if (sources.FirstOrDefault(source => source.Source.Path == path) is not { } project)
			return [];

		return
		[
			.. borrows.Select(hint => new EditorInlayHint(hint.Span,
				hint.Mutable ? "borrow mutable" : "borrow",
				ParameterHint: true,
				PaddingRight: true)),
			.. generics.Select(hint => new EditorInlayHint(
				project.Source.Span(hint.Callee.Start + hint.Callee.Length, 0),
				hint.Label,
				ParameterHint: false,
				PaddingRight: false)),
		];
	}

	private (IReadOnlyList<EditorBorrowHint> Borrows, IReadOnlyList<EditorGenericHint> Generics) CollectInlayHints(
		IReadOnlyList<ProjectSource> sources,
		string path)
	{
		var units = ReadEditorUnits(sources, new());
		var declarations = CollectDeclarations(units, [], editorAnalysis: true);
		List<EditorBorrowHint> borrows = [];
		List<EditorGenericHint> generics = [];
		foreach (var function in declarations.Functions.Values
			         .Where(function => function.Declaration.Span.Path == path).ToArray())
			_ = new FunctionLowerer(function, declarations, [], borrows, inferredGenerics: generics).Lower();

		return ([.. borrows.Distinct().OrderBy(hint => hint.Span.Start)],
			[.. generics.Distinct().OrderBy(hint => hint.Callee.Start)]);
	}
}
