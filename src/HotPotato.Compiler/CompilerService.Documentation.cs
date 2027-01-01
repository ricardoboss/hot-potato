using HotPotato.Compiler.Semantics;
using HotPotato.Syntax;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler;

public sealed partial class CompilerService
{
	public IReadOnlyList<(AstNode Declaration, SourceSpan Comment, string Markdown,
		IReadOnlyDictionary<string, SourceSpan?> References)> ResolveDocumentationReferences(
		IReadOnlyList<ProjectSource> sources,
		string path,
		Func<string, IReadOnlyList<string>> extractReferences)
	{
		var units = ReadEditorUnits(sources, new());
		var target = units.FirstOrDefault(unit => unit.Project?.Source.Path == path);
		if (target.Project is null)
		{
			var sdkUnit = SdkDeclarations.Units.FirstOrDefault(unit => unit.Project.Source.Path == path);
			target = (sdkUnit.Ast, sdkUnit.Project);
		}

		if (target.Project is not { } project)
			return [];

		var declarations = CollectDeclarations(units, [], editorAnalysis: true);
		var scope = new SourceScope(project,
			[.. target.Ast.Children.Where(node => node.Kind == AstKind.Import).Select(node => node.Value!)]);
		var result = new List<(AstNode Declaration, SourceSpan Comment, string Markdown,
			IReadOnlyDictionary<string, SourceSpan?> References)>();
		foreach (var (node, owner, callable) in DocumentableDeclarations(target.Ast, null, null))
		{
			var markdown = DocumentationComment.Read(project.Source, node);
			if (markdown.Length == 0)
				continue;

			var references = extractReferences(markdown).Distinct(StringComparer.Ordinal)
				.ToDictionary(name => name,
					name => declarations.ResolveDocumentationReference(name, scope, owner, callable),
					StringComparer.Ordinal);
			result.Add((node, DocumentationCommentSpan(project.Source, node), markdown, references));
		}

		return result;
	}

	private static IEnumerable<(AstNode Node, AstNode? Owner, AstNode? Callable)> DocumentableDeclarations(
		AstNode node, AstNode? owner, AstNode? callable)
	{
		if (node.Kind is AstKind.Class or AstKind.Struct or AstKind.Enum or AstKind.Interface)
			owner = node;

		if (node.Kind is AstKind.Function or AstKind.Operator or AstKind.Constructor or AstKind.Case)
			callable = node;

		if (node.Kind is AstKind.Class or AstKind.Struct or AstKind.Enum or AstKind.Interface or AstKind.Function or AstKind.Operator or
		    AstKind.Constructor or AstKind.Constant or AstKind.Field or AstKind.Property or
		    AstKind.Event or AstKind.Case or AstKind.Parameter or AstKind.GenericParameter or AstKind.Accessor)
			yield return (node, owner, callable);

		foreach (var child in node.Children.Where(child => child.Kind is AstKind.Class or AstKind.Struct or
			         AstKind.Enum or AstKind.Interface or AstKind.Function or AstKind.Operator or AstKind.Constructor or AstKind.Constant or
			         AstKind.Field or AstKind.Property or AstKind.Event or AstKind.EnumCaseList or AstKind.Case or
			         AstKind.ParameterList or AstKind.NamedParameters or AstKind.Parameter or
			         AstKind.GenericParameters or AstKind.GenericParameter or AstKind.Accessor))
		foreach (var declaration in DocumentableDeclarations(child, owner, callable))
			yield return declaration;
	}

	private static SourceSpan DocumentationCommentSpan(SourceText source, AstNode declaration)
	{
		var end = source.Text[..declaration.Span.Start].TrimEnd(' ', '\t').Length;
		var start = end;
		while (start > 0)
		{
			var previous = start > 1 ? source.Text.LastIndexOf('\n', start - 2) + 1 : 0;
			if (!source.Text[previous..start].TrimStart(' ', '\t').StartsWith("///", StringComparison.Ordinal))
				break;

			start = previous;
		}

		return source.Span(start, end - start);
	}
}
