using HotPotato.Syntax.Ast;

namespace HotPotato.Syntax;

public static class DeclarationText
{
	public static bool IsPublic(AstNode node) =>
		node.Children.Any(child => child is { Kind: AstKind.Visibility, Value: "public", });

	public static AstNode[] Members(AstNode declaration) => declaration.Kind == AstKind.Enum
		? [.. declaration.Children.Where(child => child.Kind == AstKind.EnumCaseList)
			.SelectMany(child => child.Children)]
		: [.. declaration.Children.Where(child => IsPublic(child) ||
			child.Children.Any(modifier => modifier is { Kind: AstKind.Visibility, Value: "protected", }))];

	public static string Signature(SourceText source, AstNode node)
	{
		if (node.Children.FirstOrDefault(child => child.Kind == AstKind.Block) is { } body)
			return source.Text[node.Span.Start..body.Span.Start].TrimEnd() + ";";

		var signature = source.Text.Substring(node.Span.Start, node.Span.Length).Trim();
		return node.Kind == AstKind.Case ? signature.TrimEnd(',') + "," : signature;
	}

	public static string Declaration(SourceText source, AstNode node)
	{
		if (node.Kind is not (AstKind.Class or AstKind.Struct or AstKind.Enum))
			return Signature(source, node);

		var brace = source.Text.IndexOf('{', node.Span.Start, node.Span.Length);
		if (brace < 0)
			return Signature(source, node);

		var header = source.Text[node.Span.Start..brace].TrimEnd();
		var members = Members(node);
		var lines = members.SelectMany(member => Signature(source, member).Split('\n')
			.Select(line => "    " + line.Trim()));
		return header + " {\n" + string.Join("\n", lines) + "\n}";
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
