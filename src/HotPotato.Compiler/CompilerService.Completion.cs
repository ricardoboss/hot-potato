using HotPotato.Compiler.Semantics;
using HotPotato.Syntax;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler;

public sealed partial class CompilerService
{
	public IReadOnlyList<CompletionSymbol> Complete(IReadOnlyList<ProjectSource> sources, string path, int offset)
	{
		var parser = new HotPotatoParserService();
		var units = ReadEditorUnits(sources, parser);

		var target = units.FirstOrDefault(unit => unit.Project?.Source.Path == path);

		if (target.Project is not { } project)
			return [];

		offset = Math.Clamp(offset, 0, project.Source.Text.Length);
		if (CompleteImportNamespaces(sources, project, offset, parser) is { } namespaces)
			return namespaces;

		var prefixStart = offset;
		while (prefixStart > 0 && IsIdentifierCharacter(project.Source.Text[prefixStart - 1]))
			prefixStart--;

		var prefix = project.Source.Text[prefixStart..offset];
		var receiverEnd = prefixStart;
		while (receiverEnd > 0 && char.IsWhiteSpace(project.Source.Text[receiverEnd - 1]))
			receiverEnd--;

		var memberAccess = receiverEnd > 0 && project.Source.Text[receiverEnd - 1] == '.';
		var receiver = memberAccess ? Receiver(parser, project.Source, receiverEnd - 1) : null;

		if (memberAccess && receiver is null)
			return [];

		List<SyntaxDiagnostic> diagnostics = [];
		var declarations = CollectDeclarations(units, diagnostics, editorAnalysis: true);
		var scope = new SourceScope(project,
			[.. target.Ast.Children.Where(node => node.Kind == AstKind.Import).Select(node => node.Value!)]);
		var function = declarations.Functions.Values
			.Where(symbol => symbol.Declaration.Span.Path == path && Contains(symbol.Body, offset))
			.OrderBy(symbol => symbol.Body.Span.Length)
			.FirstOrDefault();
		var candidates = function is null
			? memberAccess ? [] : declarations.VisibleCompletions(scope)
			: new FunctionLowerer(function, declarations, diagnostics).CompleteAt(offset, receiver);

		var visible = candidates.Where(candidate => candidate.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
			.DistinctBy(candidate => candidate.Name)
			.ToArray();
		IEnumerable<CompletionSymbol> imports = memberAccess
			? []
			: declarations.ImportableTypes(scope, prefix)
				.Where(candidate => visible.All(symbol => symbol.Name != candidate.Name));

		return [.. visible.Concat(imports).OrderBy(candidate => candidate.Name, StringComparer.Ordinal)
			.ThenBy(candidate => candidate.ImportNamespace, StringComparer.Ordinal)];
	}

	public IReadOnlyList<CompletionSymbol> SuggestTypeImports(
		IReadOnlyList<ProjectSource> sources,
		string path,
		SourceSpan span)
	{
		var units = ReadEditorUnits(sources, new());
		var target = units.FirstOrDefault(unit => unit.Project?.Source.Path == path);
		if (target.Project is not { } project || FindTypeReference(target.Ast, span) is not { Value: { } name, } use)
			return [];

		var declarations = CollectDeclarations(units, [], editorAnalysis: true);
		var scope = new SourceScope(project,
			[.. target.Ast.Children.Where(node => node.Kind == AstKind.Import).Select(node => node.Value!)]);
		return [.. declarations.ImportableTypes(scope, name, use.Kind == AstKind.BaseClass)
			.Where(candidate => candidate.Name == name)];
	}

	private static AstNode? FindTypeReference(AstNode node, SourceSpan span)
	{
		if (node.Span.Start == span.Start && node.Span.Length == span.Length &&
		    node.Kind is AstKind.Type or AstKind.BaseClass)
			return node;

		foreach (var child in node.Children)
			if (FindTypeReference(child, span) is { } reference)
				return reference;

		return null;
	}

	private static List<(AstNode Ast, ProjectSource? Project)> ReadEditorUnits(
		IReadOnlyList<ProjectSource> sources,
		HotPotatoParserService parser)
	{
		var units = new List<(AstNode Ast, ProjectSource? Project)>();
		foreach (var source in sources)
		{
			var parsed = parser.Parse(source.Source.Text, source.Source.Path);
			var ast = AstBuilder.Build(parsed) ?? RecoverDeclarations(AstBuilder.BuildRecovered(parsed));
			units.Add((ast, source));
		}

		return units;
	}

	private static bool IsIdentifierCharacter(char value) => char.IsLetterOrDigit(value) || value == '_';

	private static bool Contains(AstNode node, int offset) =>
		offset >= node.Span.Start && offset <= node.Span.Start + node.Span.Length;

	private static AstNode? Receiver(HotPotatoParserService parser, SourceText source, int dot)
	{
		// The strict compilation grammar stays unchanged. Parse an existing receiver fragment from
		// the recovered token stream; never synthesize an identifier or modify the document.
		var tokens = parser.Tokenize(source.Text[..dot], source.Path)
			.Tokens
			.Where(token => token is { IsTrivia: false, Span.Length: > 0 })
			.ToArray();
		var lower = Math.Max(0, tokens.Length - 64);

		for (var index = tokens.Length - 1; index >= lower; index--)
			if (tokens[index].Text is ";" or "{" or "}")
			{
				lower = index + 1;

				break;
			}

		for (var index = lower; index < tokens.Length; index++)
		{
			var text = source.Text[tokens[index].Span.Start..dot];
			var parsed = parser.ParseExpression(text, source.Path);

			if (AstBuilder.Build(parsed) is { } expression)
				return expression;
		}

		return null;
	}

	private static AstNode RecoverDeclarations(AstNode root) => root with
	{
		Children = [.. root.Children.Select(RecoverDeclaration).OfType<AstNode>()],
	};

	private static AstNode? RecoverDeclaration(AstNode node)
	{
		if (node.Kind == AstKind.Invalid || node.Value is null)
			return null;

		if (node.Kind is AstKind.Class or AstKind.Struct or AstKind.Enum or AstKind.Interface)
			node = node with
			{
				Children =
				[
					.. node.Children.Select(child =>
							child.Kind is AstKind.Function or AstKind.Constructor or AstKind.Field or AstKind.Property
								or AstKind.Event or AstKind.Case
								? RecoverDeclaration(child)
								: child)
						.OfType<AstNode>()
				],
			};

		if (node.Kind is AstKind.Function or AstKind.Constructor &&
		    !node.Children.Any(child => child.Kind == AstKind.Block ||
		                                child is { Kind: AstKind.Modifier, Value: "abstract" or "external", }))
			return null;

		return node.Children.All(CompleteHeader) ? node : null;
	}

	private static bool CompleteHeader(AstNode node) => node.Kind == AstKind.Block ||
	                                                    node.Kind != AstKind.Invalid &&
	                                                    (node.Kind is not (AstKind.Type or AstKind.Parameter
		                                                     or AstKind.BaseClass or AstKind.Identifier) ||
	                                                     node.Value is not null) &&
	                                                    node.Children.All(CompleteHeader);
}
