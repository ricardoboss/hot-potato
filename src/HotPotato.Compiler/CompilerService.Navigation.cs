using HotPotato.Compiler.Semantics;
using HotPotato.Syntax;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler;

public sealed partial class CompilerService
{
	public IReadOnlyList<CompletionSymbol> InspectSymbol(IReadOnlyList<ProjectSource> sources, string path, int offset)
	{
		if (sources.FirstOrDefault(source => source.Source.Path == path) is not { } project)
			return [];

		var parser = new HotPotatoParserService();
		var tokens = parser.Tokenize(project.Source.Text, path).Tokens.Where(token => !token.IsTrivia).ToArray();
		var index = Array.FindIndex(tokens, token => token.Span.Start <= offset &&
		                                            offset <= token.Span.Start + token.Span.Length &&
		                                            token.Text.Length > 0 &&
		                                            !char.IsDigit(token.Text[0]) &&
		                                            token.Text.All(IsIdentifierCharacter));
		if (index < 0)
			return [];

		var selected = tokens[index];
		var parsed = parser.Parse(project.Source.Text, path);
		var ast = AstBuilder.Build(parsed) ?? AstBuilder.BuildRecovered(parsed);
		var matching = tokens.Where(token => token.Kind == selected.Kind && token.Text == selected.Text).ToArray();
		if (FindNamedDeclaration(ast, selected, matching, project.Source) is { } declaration)
		{
			var kind = declaration.Kind switch
			{
				AstKind.Class or AstKind.Struct or AstKind.Enum or AstKind.Interface or AstKind.GenericParameter => CompletionKind.Type,
				AstKind.Function or AstKind.Constructor => CompletionKind.Function,
				AstKind.Field => CompletionKind.Field,
				AstKind.Property or AstKind.Event => CompletionKind.Property,
				AstKind.Constant => CompletionKind.Constant,
				AstKind.Case => CompletionKind.EnumMember,
				_ => CompletionKind.Variable,
			};

			return [new(selected.Text, kind, Definition: new(selected.Text, project.Source, declaration, false))];
		}

		var exact = Complete(sources, path, selected.Span.Start + selected.Span.Length)
			.Where(symbol => symbol.Name == selected.Text && symbol.ImportNamespace is null).ToArray();
		if (exact.Length > 0)
			return exact;

		var start = index;
		while (start >= 2 && tokens[start - 1].Text == "." && tokens[start - 2].Text.All(IsIdentifierCharacter))
			start -= 2;

		if (start == index)
			return [];

		var name = string.Concat(tokens[start..(index + 1)].Select(token => token.Text));
		var units = ReadEditorUnits(sources, parser);
		var target = units.First(unit => unit.Project?.Source.Path == path);
		var declarations = CollectDeclarations(units, [], editorAnalysis: true);
		var scope = new SourceScope(project,
			[.. target.Ast.Children.Where(node => node.Kind == AstKind.Import).Select(node => node.Value!)]);

		return declarations.QualifiedCompletions(name, scope);
	}

	private static AstNode? FindNamedDeclaration(
		AstNode node,
		SyntaxToken token,
		IReadOnlyList<SyntaxToken> matching,
		SourceText source)
	{
		if (!Contains(node, token.Span.Start))
			return null;

		if (IsReferenceDeclaration(node) && node.Value == token.Text &&
		    SymbolNameSpan(node, matching, source) == token.Span)
			return node;

		foreach (var child in node.Children)
			if (FindNamedDeclaration(child, token, matching, source) is { } declaration)
				return declaration;

		return null;
	}

	public IReadOnlyList<EditorSignature> SignatureHelp(IReadOnlyList<ProjectSource> sources, string path, int offset)
	{
		if (sources.FirstOrDefault(source => source.Source.Path == path) is not { } project)
			return [];

		var parser = new HotPotatoParserService();
		var tokens = parser.Tokenize(project.Source.Text[..Math.Clamp(offset, 0, project.Source.Text.Length)], path)
			.Tokens.Where(token => token is { IsTrivia: false, Span.Length: > 0 }).ToArray();
		var calls = new Stack<int>();
		for (var i = 0; i < tokens.Length; i++)
			if (tokens[i].Text == "(")
				calls.Push(i);
			else if (tokens[i].Text == ")" && calls.Count > 0)
				_ = calls.Pop();

		var units = ReadEditorUnits(sources, parser);
		var declarations = CollectDeclarations(units, [], editorAnalysis: true);
		var function = declarations.Functions.Values
			.Where(symbol => symbol.Declaration.Span.Path == path && Contains(symbol.Body, offset))
			.OrderBy(symbol => symbol.Body.Span.Length)
			.FirstOrDefault();
		if (function is null)
			return [];

		foreach (var call in calls)
		{
			if (Receiver(parser, project.Source, tokens[call].Span.Start) is not { } callee)
				continue;

			while (callee is { Kind: AstKind.Unary, Children: [var operand], })
				callee = operand;

			var argument = ActiveArgument(tokens, call + 1);
			var signature = new FunctionLowerer(function, declarations, [])
				.SignatureForCall(offset, callee, argument.Index, argument.Name);
			if (signature is not null)
				return [signature];
		}

		return [];
	}

	public IReadOnlyList<EditorDefinition> ResolveEditorDefinition(
		IReadOnlyList<ProjectSource> sources,
		SourceSpan span)
	{
		var sdkUnit = SdkDeclarations.Units.FirstOrDefault(unit => unit.Project.Source.Path == span.Path);
		if (sdkUnit.Project is { } sdkProject && FindDeclaration(sdkUnit.Ast, span) is { } sdkDeclaration)
			return [new(sdkDeclaration.Value!, sdkProject.Source, sdkDeclaration, true)];

		if (sources.FirstOrDefault(source => source.Source.Path == span.Path) is not { } project)
			return [];

		var parsed = new HotPotatoParserService().Parse(project.Source.Text, project.Source.Path);
		var ast = AstBuilder.Build(parsed) ?? AstBuilder.BuildRecovered(parsed);
		return FindDeclaration(ast, span) is { } declaration
			? [new(declaration.Value!, project.Source, declaration, false)]
			: [];
	}

	private static AstNode? FindDeclaration(AstNode node, SourceSpan span)
	{
		if (node.Span.Start == span.Start && node.Span.Length == span.Length && node.Value is not null &&
		    node.Kind is AstKind.Class or AstKind.Struct or AstKind.Enum or AstKind.Interface or AstKind.Function or AstKind.Constructor or
			    AstKind.Field or AstKind.Property or AstKind.Event or AstKind.Constant or AstKind.Case or AstKind.Parameter or
			    AstKind.GenericParameter or AstKind.Variable)
			return node;

		foreach (var child in node.Children)
			if (FindDeclaration(child, span) is { } declaration)
				return declaration;

		return null;
	}

	private static (int Index, string? Name) ActiveArgument(SyntaxToken[] tokens, int start)
	{
		var depth = 0;
		var index = 0;
		var first = start;
		for (var i = start; i < tokens.Length; i++)
		{
			switch (tokens[i].Text)
			{
				case "(" or "[" or "{":
					depth++;

					break;
				case ")" or "]" or "}":
					depth--;

					break;
				case "," when depth == 0:
					index++;
					first = i + 1;

					break;
			}
		}

		return (index, first + 1 < tokens.Length && tokens[first + 1].Text == ":" ? tokens[first].Text : null);
	}
}
