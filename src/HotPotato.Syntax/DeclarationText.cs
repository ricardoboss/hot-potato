using HotPotato.Syntax.Ast;

namespace HotPotato.Syntax;

public static class DeclarationText
{
	public static bool IsPublic(AstNode node) =>
		node.Children.Any(child => child is { Kind: AstKind.Visibility, Value: "public", });

	public static AstNode[] Members(AstNode declaration) => declaration.Kind == AstKind.Enum
		? [.. declaration.Children.Where(child => child.Kind == AstKind.EnumCaseList)
			.SelectMany(child => child.Children)]
		: [.. declaration.Children.Where(child => declaration.Kind == AstKind.Interface && child.Kind is (AstKind.Operator or AstKind.Function) ||
			IsPublic(child) ||
			child.Children.Any(modifier => modifier is { Kind: AstKind.Visibility, Value: "protected", }))];

	public static string Signature(SourceText source, AstNode node)
	{
		if (node.Children.FirstOrDefault(child => child.Kind == AstKind.Block) is { } body)
			return Unindent(source, node.Span.Start, body.Span.Start) + ";";

		var signature = Unindent(source, node.Span.Start, node.Span.Start + node.Span.Length);
		return node.Kind == AstKind.Case ? signature.TrimEnd(',') + "," : signature;
	}

	public static string Declaration(SourceText source, AstNode node)
	{
		if (node.Kind is not (AstKind.Class or AstKind.Struct or AstKind.Enum or AstKind.Interface or AstKind.PrimitiveDeclaration))
			return Signature(source, node);

		var brace = source.Text.IndexOf('{', node.Span.Start, node.Span.Length);
		if (brace < 0)
			return Signature(source, node);

		var header = Unindent(source, node.Span.Start, brace);
		var members = Members(node);
		var lines = members.SelectMany(member => Signature(source, member).Split('\n')
			.Select(line => "    " + line));
		return header + " {\n" + string.Join("\n", lines) + "\n}";
	}

	private static string Unindent(SourceText source, int start, int end)
	{
		var line = start == 0 ? 0 : source.Text.LastIndexOf('\n', start - 1) + 1;
		var indentation = source.Text[line..start];
		var text = source.Text[start..end].Replace("\r\n", "\n").TrimEnd();

		if (indentation.Length == 0 || indentation.Any(character => character is not (' ' or '\t')))
			return text;

		return string.Join("\n", text.Split('\n').Select((part, index) =>
			index > 0 && part.StartsWith(indentation, StringComparison.Ordinal) ? part[indentation.Length..] : part));
	}

	public static string Stub(SourceText source, AstNode declaration)
	{
		var markdown = DocumentationComment.Read(source, declaration);
		var documentation = markdown.Length == 0
			? ""
			: string.Join("\n", markdown.Split('\n').Select(line => line.Length == 0 ? "///" : "/// " + line)) + "\n";

		return "// Generated SDK declaration, not application source.\n\n" + documentation +
		       Declaration(source, declaration) + "\n";
	}
}
