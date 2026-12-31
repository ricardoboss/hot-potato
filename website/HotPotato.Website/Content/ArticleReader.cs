using System.Text.RegularExpressions;
using HotPotato.Website.Components;
using Microsoft.AspNetCore.Components;
using RazorRenderer = Microsoft.AspNetCore.Components.Web.HtmlRenderer;
using Markdig;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace HotPotato.Website.Content;

internal static class ArticleReader
{
	private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().UseAdvancedExtensions().Build();

	public static Task<Article> Read(string root, string file, RazorRenderer html, SiteEdition edition)
	{
		var slug = Path.GetRelativePath(root, file).Replace('\\', '/')[..^3];
		var raw = File.ReadAllText(file).Replace("\r\n", "\n");
		raw = Regex.Replace(raw, @"(?m)^\{\{device-example:([A-Za-z0-9]+\.hp)\}\}$", match =>
		{
			var path = Path.Combine(root, "..", "..", "examples", "device", match.Groups[1].Value);
			var source = File.ReadAllText(path).TrimEnd();

			return "```hotpotato-device lilygo-t5-v2-4-q299-a\n" + source + "\n```";
		});

		return ReadText(slug, raw, html, edition);
	}

	public static async Task<Article> ReadText(string slug, string raw, RazorRenderer html, SiteEdition edition)
	{
		raw = raw.Replace("\r\n", "\n");
		var parts = raw.Split("---\n", 3);

		if (parts.Length != 3 || parts[0].Length != 0)
			throw new InvalidOperationException($"Missing front matter: {slug}");

		var fields = parts[1]
			.Split('\n', StringSplitOptions.RemoveEmptyEntries)
			.Select(line => line.Split(':', 2))
			.ToDictionary(pair => pair[0], pair => pair[1].Trim(), StringComparer.Ordinal);
		var markdown = parts[2];
		var document = Markdown.Parse(markdown, Pipeline);
		foreach (var link in document.Descendants<LinkInline>())
			if (link.Url is { } url)
				link.Url = edition.Link(url.StartsWith('#') ? $"/{slug}/{url}" : url);

		using var writer = new StringWriter();
		var renderer = new HtmlRenderer(writer);
		Pipeline.Setup(renderer);
		var snippets = new Dictionary<string, string>(StringComparer.Ordinal);

		foreach (var block in document.Descendants<FencedCodeBlock>()
			         .Where(block => block.Info is "hotpotato" or "hotpotato-run" or "hotpotato-error" or "hotpotato-device"))
		{
			var source = block.Lines.ToString();

			if (snippets.ContainsKey(source))
				continue;

			snippets[source] = await html.Dispatcher.InvokeAsync(async () =>
			{
				var component = await html.RenderComponentAsync<HighlightedCode>(
					ParameterView.FromDictionary(new Dictionary<string, object?>
					{
						[nameof(HighlightedCode.Source)] = source,
					}));

				return component.ToHtmlString();
			});
		}

		var code = new CodeRenderer(slug == "playground", snippets);
		renderer.ObjectRenderers.Insert(0, code);
		_ = renderer.Render(document);
		writer.Flush();
		var headings = document.Descendants<HeadingBlock>()
			.Where(heading => heading.Level == 2 && heading.GetAttributes().Id is not null)
			.Select(heading => new Heading(heading.GetAttributes().Id!,
				string.Concat(
					heading.Inline?.Descendants<LiteralInline>().Select(literal => literal.Content.ToString()) ?? [])))
			.ToArray();

		return new(slug,
			fields["title"],
			fields.GetValueOrDefault("description") ?? "",
			markdown,
			writer.ToString(),
			headings,
			code.Samples);
	}
}
