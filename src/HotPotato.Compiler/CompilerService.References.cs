using HotPotato.Compiler.Semantics;
using HotPotato.Grammar;
using HotPotato.Syntax;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler;

public sealed partial class CompilerService
{
	public IReadOnlyList<EditorReference> FindReferences(
		IReadOnlyList<ProjectSource> sources,
		string path,
		int offset,
		bool includeDeclaration = true)
	{
		var parser = new HotPotatoParserService();
		if (sources.FirstOrDefault(source => source.Source.Path == path) is not { } selected)
			return [];

		var token = parser.Tokenize(selected.Source.Text, path).Tokens.FirstOrDefault(token =>
			token.Kind == SyntaxTokenKind.Identifier &&
			token.Span.Start <= offset && offset <= token.Span.Start + token.Span.Length);
		var name = token?.Text;
		var selection = token?.Span;
		if (token is null)
		{
			var parsed = parser.Parse(selected.Source.Text, path);
			var ast = AstBuilder.Build(parsed) ?? AstBuilder.BuildRecovered(parsed);
			var interpolation = FindInterpolation(ast, offset);
			if (interpolation?.Value is not { } variable)
				return [];

			name = variable;
			selection = SymbolNameSpan(interpolation, [], selected.Source);
		}

		var occurrences = ReferenceOccurrences(sources, name!, parser);
		var definition = occurrences.FirstOrDefault(reference => reference.Span == selection)?.Definition;
		if (definition is null)
			return [];

		return [.. occurrences.Where(reference => reference.Definition.Span == definition.Span &&
			(includeDeclaration || !reference.IsDeclaration))];
	}

	public IReadOnlyList<EditorReference> RenameReferences(
		IReadOnlyList<ProjectSource> sources,
		string path,
		int offset,
		string newName)
	{
		var parser = new HotPotatoParserService();
		if (parser.Tokenize(newName).Tokens.Where(t => t.Span.Length > 0).ToArray() is not
		    [{ Kind: SyntaxTokenKind.Identifier, Span.Start: 0 } token] || token.Text != newName)
			throw new ArgumentException("Rename requires a valid identifier.", nameof(newName));

		var references = FindReferences(sources, path, offset);
		if (references.FirstOrDefault(reference => reference.IsDeclaration) is not { } declaration ||
		    declaration.Definition.IsSdk ||
		    sources.FirstOrDefault(source => source.Source.Path == path) is not { } selected)
			return [];

		var editable = sources.Where(source => source.Package == selected.Package).ToArray();
		if (references.Any(reference => editable.All(source => source.Source.Path != reference.Span.Path)))
			throw new InvalidOperationException("The selected symbol belongs to a dependency.");

		// Check the proposed name in the edited snapshot, rather than assuming it cannot capture
		// an existing symbol or make a reference ambiguous.
		var edits = references.GroupBy(reference => reference.Span.Path)
			.ToDictionary(group => group.Key!, group => group.OrderBy(reference => reference.Span.Start).ToArray());
		var replacementSources = sources.Select(source =>
		{
			if (source.Source.Path is not { } sourcePath || !edits.TryGetValue(sourcePath, out var changes))
				return source;

			var text = source.Source.Text;
			foreach (var change in changes.Reverse())
				text = text.Remove(change.Span.Start, change.Span.Length).Insert(change.Span.Start, newName);

			return source with { Source = new(text, sourcePath), };
		}).ToArray();
		var existingErrors = Compile(sources).Diagnostics.Where(diagnostic => !diagnostic.IsWarning)
			.GroupBy(diagnostic => diagnostic.Code).ToDictionary(group => group.Key, group => group.Count());
		var newErrors = Compile(replacementSources).Diagnostics.Where(diagnostic => !diagnostic.IsWarning)
			.GroupBy(diagnostic => diagnostic.Code);
		if (newErrors.Any(group => group.Count() > existingErrors.GetValueOrDefault(group.Key)))
			throw new InvalidOperationException("The new name introduces a compiler diagnostic.");

		var expected = references.Select(reference =>
		{
			var shift = edits[reference.Span.Path!].TakeWhile(edit => edit.Span.Start < reference.Span.Start)
				.Sum(edit => newName.Length - edit.Span.Length);

			return (reference.Span.Path, Start: reference.Span.Start + shift);
		}).ToHashSet();
		var declarationStart = edits[declaration.Span.Path!]
			.TakeWhile(edit => edit.Span.Start < declaration.Span.Start)
			.Sum(edit => newName.Length - edit.Span.Length) + declaration.Span.Start;
		var renamed = FindReferences(replacementSources, declaration.Span.Path!, declarationStart);
		if (!expected.SetEquals(renamed.Select(reference => (reference.Span.Path, reference.Span.Start))))
			throw new InvalidOperationException("The new name conflicts with an existing symbol.");

		return references;
	}

	private IReadOnlyList<EditorReference> ReferenceOccurrences(
		IReadOnlyList<ProjectSource> sources,
		string name,
		HotPotatoParserService parser)
	{
		var units = ReadEditorUnits(sources, parser);
		var declarations = CollectDeclarations(units, [], editorAnalysis: true);
		List<EditorReference> result = [];
		foreach (var (ast, project) in units)
		{
			if (project is null)
				continue;

			var scope = new SourceScope(project,
				[.. ast.Children.Where(node => node.Kind == AstKind.Import).Select(node => node.Value!)]);
			var tokens = parser.Tokenize(project.Source.Text, project.Source.Path).Tokens
				.Where(token => token.Kind == SyntaxTokenKind.Identifier && token.Text == name).ToArray();
			var functions = declarations.Functions.Values
				.Where(function => function.Declaration.Span.Path == project.Source.Path).ToArray();
			Visit(ast, null, null, null, null, null);

			void Visit(
				AstNode node,
				AstNode? parent,
				AstNode? call,
				AstNode? construction,
				AstNode? match,
				AstNode? arm)
			{
				if (node.Kind == AstKind.Call)
					call = node;
				if (node.Kind == AstKind.New)
					construction = node;
				if (node.Kind == AstKind.Match)
					match = node;
				if (node.Kind == AstKind.MatchArm)
					arm = node;

				if (node.Value is { } value && (value == name || value.EndsWith("." + name, StringComparison.Ordinal)) &&
				    SymbolNameSpan(node, tokens, project.Source) is { } span)
				{
					var isDeclaration = IsReferenceDeclaration(node) ||
					                    node.Kind == AstKind.Pattern &&
					                    parent?.Kind is AstKind.Pattern or AstKind.DoErrorPattern;
					EditorDefinition? definition = isDeclaration
						? Declarations.EditorDefinition(node, scope)
						: ResolveReference(node, parent, call, construction, match, arm, span);

					if (definition is not null)
						result.Add(new(project.Source, span, definition, isDeclaration));
				}

				foreach (var child in node.Children)
					Visit(child, node, call, construction, match, arm);
			}

			EditorDefinition? ResolveReference(
				AstNode node,
				AstNode? parent,
				AstNode? call,
				AstNode? construction,
				AstNode? match,
				AstNode? arm,
				SourceSpan span)
			{
				if (node.Kind is AstKind.Type or AstKind.BaseClass)
					return declarations.EditorTypeDefinition(node.Value!, scope);

				if (node.Kind is not (AstKind.Identifier or AstKind.MemberAccess or AstKind.Argument or
				    AstKind.Initializer or AstKind.Pattern or AstKind.InterpolationVariable))
					return null;

				var function = functions.Where(function => Contains(function.Body, span.Start))
					.OrderBy(function => function.Body.Span.Length).FirstOrDefault();
				if (function is null)
					return declarations.QualifiedCompletions(node.Value!, scope)
						.SingleOrDefault()?.Definition;

				return new FunctionLowerer(function, declarations, []).ResolveEditorReference(node,
					parent?.Kind == AstKind.Call && parent.Children[0] == node,
					call,
					construction,
					match,
					arm,
					span.Start);
			}
		}

		return [.. result.DistinctBy(reference => reference.Span)];
	}

	private static AstNode? FindInterpolation(AstNode node, int offset)
	{
		if (!Contains(node, offset))
			return null;

		if (node.Kind == AstKind.InterpolationVariable)
			return node;

		foreach (var child in node.Children)
			if (FindInterpolation(child, offset) is { } variable)
				return variable;

		return null;
	}

	private static bool IsReferenceDeclaration(AstNode node) => node.Kind is
		AstKind.Class or AstKind.Struct or AstKind.Enum or AstKind.Interface or AstKind.Function or AstKind.Constructor or
		AstKind.Constant or AstKind.Variable or AstKind.Parameter or AstKind.Property or AstKind.Field or
		AstKind.Event or AstKind.Case or AstKind.GenericParameter;

	private static SourceSpan? SymbolNameSpan(AstNode node, IReadOnlyList<SyntaxToken> tokens, SourceText source)
	{
		if (node is { Kind: AstKind.InterpolationVariable, Value: { } variable })
		{
			var relative = source.Text.AsSpan(node.Span.Start + 1, node.Span.Length - 2).IndexOf(variable);
			return relative < 0 ? null : source.Span(node.Span.Start + 1 + relative, variable.Length);
		}

		if (!IsReferenceDeclaration(node) &&
		    node.Kind is not (AstKind.Type or AstKind.BaseClass or AstKind.Identifier or AstKind.MemberAccess or
			    AstKind.Argument or AstKind.Pattern or AstKind.Initializer))
			return null;

		var candidates = tokens.Where(token => token.Span.Start >= node.Span.Start &&
			token.Span.Start + token.Span.Length <= node.Span.Start + node.Span.Length &&
			node.Children.All(child => child.Span == node.Span || !Contains(child, token.Span.Start)))
			.ToArray();

		return candidates.LastOrDefault()?.Span;
	}
}
