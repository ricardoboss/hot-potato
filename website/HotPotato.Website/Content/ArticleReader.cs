using Markdig;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace HotPotato.Website.Content;

internal static class ArticleReader
{
	private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().UseAdvancedExtensions().Build();

	public static Article Read(string root, string file)
	{
		var slug = Path.GetRelativePath(root, file).Replace('\\', '/')[..^3];
		var raw = File.ReadAllText(file).Replace("\r\n", "\n");
		var parts = raw.Split("---\n", 3);
		if (parts.Length != 3 || parts[0].Length != 0)
			throw new InvalidOperationException($"Missing front matter: {file}");

		var fields = parts[1].Split('\n', StringSplitOptions.RemoveEmptyEntries)
			.Select(line => line.Split(':', 2))
			.ToDictionary(pair => pair[0], pair => pair[1].Trim(), StringComparer.Ordinal);
		var markdown = parts[2];
		var document = Markdown.Parse(markdown, Pipeline);
		using var writer = new StringWriter();
		var renderer = new HtmlRenderer(writer);
		Pipeline.Setup(renderer);
		var code = new CodeRenderer();
		renderer.ObjectRenderers.Insert(0, code);
		_ = renderer.Render(document);
		writer.Flush();
		var headings = document.Descendants<HeadingBlock>()
			.Where(heading => heading.Level == 2 && heading.GetAttributes().Id is not null)
			.Select(heading => new Heading(heading.GetAttributes().Id!, string.Concat(heading.Inline?.Descendants<LiteralInline>().Select(literal => literal.Content.ToString()) ?? [])))
			.ToArray();

		return new(slug, fields["title"], fields.GetValueOrDefault("description") ?? "", markdown, writer.ToString(), headings, code.Samples);
	}
}
