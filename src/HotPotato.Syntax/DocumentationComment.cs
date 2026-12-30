using HotPotato.Syntax.Ast;

namespace HotPotato.Syntax;

public static class DocumentationComment
{
	public static string Read(SourceText source, AstNode declaration)
	{
		var before = source.Text[..declaration.Span.Start].TrimEnd(' ', '\t');
		if (!before.EndsWith('\n'))
			return "";

		var lines = before[..^1].Split('\n');
		var comments = new List<string>();
		for (var index = lines.Length - 1; index >= 0; index--)
		{
			var line = lines[index].TrimEnd('\r').TrimStart(' ', '\t');
			if (!line.StartsWith("///", StringComparison.Ordinal))
				break;

			var content = line[3..];
			comments.Add(content.StartsWith(' ') ? content[1..] : content);
		}

		comments.Reverse();

		return string.Join("\n", comments);
	}
}
