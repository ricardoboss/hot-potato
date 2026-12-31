using HotPotato.Grammar;
using HotPotato.Syntax;

namespace HotPotato.Compiler;

public sealed partial class CompilerService
{
	private IReadOnlyList<CompletionSymbol>? CompleteImportNamespaces(
		IReadOnlyList<ProjectSource> sources,
		ProjectSource project,
		int offset,
		HotPotatoParserService parser)
	{
		var tokenized = parser.Tokenize(project.Source.Text[..offset], project.Source.Path);
		if (tokenized.Tokens.Any(token =>
			    token.Kind == SyntaxTokenKind.LineComment && token.Span.Start + token.Span.Length == offset))
			return null;

		var tokens = tokenized.Tokens.Where(token => token is { IsTrivia: false, Span.Length: > 0 }).ToArray();
		var index = 0;
		while (index < tokens.Length)
		{
			var keyword = tokens[index++];
			if (keyword.Text != "import" || keyword.Span.Start + keyword.Span.Length == offset)
				return null;

			var segments = new List<string>();
			var expectingName = true;
			var completed = false;
			while (index < tokens.Length)
			{
				var token = tokens[index++];
				if (token.Text == ";")
				{
					completed = true;

					break;
				}

				if (token.Text == "import")
				{
					// Recover a new import when the preceding semicolon has not yet been typed.
					index--;
					completed = true;

					break;
				}

				if (expectingName && token.Kind == SyntaxTokenKind.Identifier)
					segments.Add(token.Text);
				else if (expectingName || token.Text != ".")
					return null;

				expectingName = !expectingName;
			}

			if (completed)
				continue;

			if (!expectingName && tokens[^1].Span.Start + tokens[^1].Span.Length != offset)
				return [];

			var prefix = expectingName ? "" : segments[^1];
			var parent = expectingName ? segments : segments.Take(segments.Count - 1);
			var qualifiedPrefix = string.Join('.', parent);
			var available = SdkDeclarations.Units.Select(unit => unit.Project)
				.Concat(sources.Where(source =>
					source.Package == project.Package || project.Dependencies.Contains(source.Package)));
			var separator = qualifiedPrefix.Length == 0 ? "" : qualifiedPrefix + ".";
			return
			[
				.. available.Select(source => source.Namespace)
					.Where(name => name.StartsWith(separator, StringComparison.Ordinal) && name.Length > separator.Length)
					.Select(name => name[separator.Length..].Split('.')[0])
					.Where(segment => segment.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
					.Distinct(StringComparer.Ordinal)
					.OrderBy(segment => segment, StringComparer.Ordinal)
					.Select(segment => new CompletionSymbol(segment, CompletionKind.Namespace, separator + segment))
			];
		}

		return null;
	}
}
