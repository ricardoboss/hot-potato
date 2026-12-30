using System.Text.RegularExpressions;
using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace HotPotato.Tooling;

public sealed partial class DocumentationMarkdown(string text)
{
	private static readonly MarkdownPipeline pipeline = new MarkdownPipelineBuilder().UseAdvancedExtensions()
		.UsePreciseSourceLocation().Build();
	private readonly MarkdownDocument document = Markdown.Parse(text, pipeline);

	public IReadOnlyList<string> References => [.. document.Descendants<ParagraphBlock>()
		.SelectMany(ReferencesIn).Select(match => match.Groups[1].Value).Distinct(StringComparer.Ordinal)];

	public string Render(Func<string, string?> format) => Replace(text, 0,
		document.Descendants<ParagraphBlock>().SelectMany(ReferencesIn), format);

	public string ForParameter(string name, Func<string, string?> format) =>
		string.Join("\n\n", document.Descendants<ParagraphBlock>()
			.Select(paragraph => (Paragraph: paragraph, Matches: ReferencesIn(paragraph).ToArray()))
			.Where(entry => entry.Matches.Any(match => match.Groups[1].Value == name))
			.Select(entry =>
			{
				var span = entry.Paragraph.Span;
				return Replace(text.Substring(span.Start, span.End - span.Start + 1), span.Start, entry.Matches, format);
			}));

	private IEnumerable<Match> ReferencesIn(ParagraphBlock paragraph)
	{
		var excluded = paragraph.Inline?.Descendants().Where(inline => inline is CodeInline or LinkInline)
			.Select(inline => inline.Span).ToArray() ?? [];
		var span = paragraph.Span;
		foreach (Match match in IdentifierReference().Matches(text, span.Start))
		{
			if (match.Index + match.Length - 1 > span.End)
				break;

			if (!excluded.Any(range => match.Index <= range.End && match.Index + match.Length - 1 >= range.Start))
				yield return match;
		}
	}

	private static string Replace(string input, int offset, IEnumerable<Match> matches, Func<string, string?> format)
	{
		foreach (var match in matches.OrderByDescending(match => match.Index))
			if (format(match.Groups[1].Value) is { } replacement)
				input = input.Remove(match.Index - offset, match.Length).Insert(match.Index - offset, replacement);

		return input;
	}

	[GeneratedRegex(@"(?<!\\)\[([a-zA-Z_]\w*(?:\.[a-zA-Z_]\w*)*)\](?!\(|\[)")]
	private static partial Regex IdentifierReference();
}
