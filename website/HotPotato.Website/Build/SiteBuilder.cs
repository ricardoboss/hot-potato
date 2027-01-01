using System.Text.Json;
using System.Text.RegularExpressions;
using HotPotato.Website.Components;
using HotPotato.Website.Content;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace HotPotato.Website.Build;

internal static class SiteBuilder
{
	public static async Task<string> Build(string website, bool check, string? area)
	{
		var repository = Path.GetFullPath(Path.Combine(website, ".."));
		var edition = SiteEdition.Read(repository, area);
		var name = edition.Versioned ? $"hotpotato-docs-{area}-v{edition.Version}" : "site";
		var output = Path.Combine(website, "HotPotato.Website", "bin", name);
		PrepareOutput(output);
		CopyTree(Path.Combine(website, "assets"), output);
		File.Copy(Path.Combine(repository, "LICENSE"), Path.Combine(output, "LICENSE"), true);

		var script = edition.IncludesCli ? await BuildPlayground(repository, website, output) : "";
		if (edition.IncludesCli)
			await WebsiteNotices.Write(repository, website, output);

		await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
		await using var html = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
		var content = Path.Combine(website, "content");
		var articles = new Dictionary<string, Article>(StringComparer.Ordinal);
		if (edition.IncludesCli)
			foreach (var file in Directory.GetFiles(content, "*.md", SearchOption.AllDirectories))
			{
				var article = await ArticleReader.Read(content, file, html, edition);
				articles.Add(article.Slug, article);
			}

		if (edition.IncludesCli)
		{
			var index = await ArticleReader.ReadText(edition.DocumentationSlug, Navigation.IndexMarkdown(articles), html, edition);
			articles.Add(index.Slug, index);
		}

		if (edition.IncludesSdk)
		{
			var pages = SdkReference.Pages(repository, out var declarations, out var namespaces);
			edition = edition with
			{
				SdkNamespaces = namespaces,
				SdkDeclarations = declarations,
			};
			foreach (var (slug, markdown) in pages)
			{
				var reference = await ArticleReader.ReadText(slug, markdown, html, edition);
				articles.Add(reference.Slug, reference);
			}

			var targets = await ArticleReader.ReadText("reference/targets",
				SdkReference.TargetsMarkdown(repository, edition.SdkNamespaces), html, edition);
			articles.Add(targets.Slug, targets);
		}

		var orderedSlugs = edition.Sections.SelectMany(section => section.Slugs);
		if (edition.IncludesCli)
			orderedSlugs = orderedSlugs.Append(edition.DocumentationSlug);

		var slugs = orderedSlugs.ToHashSet(StringComparer.Ordinal);
		if (!slugs.SetEquals(articles.Keys.Where(slug => slug != "playground")))
			throw new InvalidOperationException("Navigation must contain each article exactly once.");

		SiteLinkValidation.Validate(edition, articles);
		if (edition.IncludesCli)
		{
			var heroSamples = HeroExample.All.Select(example =>
				(Slug: $"home/{example.FileName}", Sample: RunnableSample.Compile(
					example.Source, example.Function, example.Arguments, example.Expected))).ToArray();
			if (check)
				await SampleChecker.Check(repository, articles.Values.SelectMany(article =>
					article.Samples.Select(sample => (article.Slug, sample))).Concat(heroSamples));
		}

		var renderPages = articles.Values.Cast<Article?>();
		if (edition.Area != "cli")
			renderPages = renderPages.Append(null);

		foreach (var article in renderPages)
		{
			var target = article is null ? output : Path.Combine(output, article.Slug);
			Directory.CreateDirectory(target);
			var rendered = await html.Dispatcher.InvokeAsync(async () =>
			{
				var parameters = ParameterView.FromDictionary(new Dictionary<string, object?>
				{
					[nameof(DocumentPage.Page)] = article,
					[nameof(DocumentPage.Articles)] = articles,
					[nameof(DocumentPage.BlazorScript)] = edition.Link("/" + script.TrimStart('/')),
					[nameof(DocumentPage.Edition)] = edition,
				});
				var component = await html.RenderComponentAsync<DocumentPage>(parameters);

				return component.ToHtmlString();
			});
			await File.WriteAllTextAsync(Path.Combine(target, "index.html"), rendered);
		}

		if (edition.Versioned)
		{
			var landing = await html.Dispatcher.InvokeAsync(async () =>
			{
				var component = await html.RenderComponentAsync<DocumentPage>(
					ParameterView.FromDictionary(new Dictionary<string, object?>
					{
						[nameof(DocumentPage.PortalHome)] = true,
						[nameof(DocumentPage.Edition)] = edition,
					}));

				return component.ToHtmlString();
			});
			await File.WriteAllTextAsync(Path.Combine(output, "portal.html"), landing);
		}

		await File.WriteAllTextAsync(Path.Combine(output, "search.json"),
			JsonSerializer.Serialize(articles.Values.Where(article => article.Slug == "reference/errors" ||
				article.Slug.StartsWith("reference/sdk/", StringComparison.Ordinal))
				.SelectMany(article => article.Headings.Select(heading => new
				{
					title = heading.Title,
					description = article.Title,
					url = edition.Link("/" + article.Slug + "/#" + heading.Id),
					text = heading.Title,
				}))
				.Concat(articles.Values.Select(article => new
				{
					title = article.Title,
					description = article.Description,
					url = edition.ArticlePath(article.Slug),
					text = article.Markdown,
				}))));

		if (edition.Versioned)
			await File.WriteAllTextAsync(Path.Combine(output, "snapshot.json"), JsonSerializer.Serialize(new
			{
				area,
				version = edition.Version,
				sdkVersion = edition.SdkVersion,
			}));

		return output;
	}

	private static async Task<string> BuildPlayground(string repository, string website, string output)
	{
		var client = Path.Combine(website, "HotPotato.Playground");
		var runtime = Path.Combine(repository, "runtime", "web");
		await ProcessRunner.Run(runtime,
			"cargo",
			"build",
			"--locked",
			"--release",
			"--target",
			"wasm32-unknown-unknown");
		await ProcessRunner.Run(client, "dotnet", "publish", "-c", "Release");
		var published = Path.Combine(client, "bin", "Release", "net11.0", "publish", "wwwroot");
		CopyTree(published, output, true);
		await ProcessRunner.Run(runtime,
			"wasm-bindgen",
			"--target",
			"web",
			"--no-typescript",
			"--out-dir",
			Path.Combine(output, "vm"),
			Path.Combine(runtime, "target", "wasm32-unknown-unknown", "release", "hotpotato_web.wasm"));

		var index = await File.ReadAllTextAsync(Path.Combine(published, "index.html"));
		var script = Regex.Match(index, "src=\"([^\"]*blazor\\.webassembly[^\"]*\\.js)\"").Groups[1].Value;
		if (script.Length == 0)
			throw new InvalidOperationException("Published Blazor bootstrap script not found.");

		return script;
	}

	private static void PrepareOutput(string directory)
	{
		var marker = Path.Combine(directory, ".hotpotato-site");

		if (Directory.Exists(directory))
		{
			if (!File.Exists(marker))
				throw new InvalidOperationException(
					$"Refusing to overwrite an unrecognized output directory: {directory}");

			Directory.Delete(directory, recursive: true);
		}

		Directory.CreateDirectory(directory);
		File.WriteAllText(marker, "Generated Hot Potato documentation");
	}

	private static void CopyTree(string source, string destination, bool skipIndex = false)
	{
		Directory.CreateDirectory(destination);

		foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
		{
			var relative = Path.GetRelativePath(source, file);

			if (skipIndex && relative is "index.html" or "index.html.br" or "index.html.gz")
				continue;

			var target = Path.Combine(destination, relative);
			Directory.CreateDirectory(Path.GetDirectoryName(target)!);
			File.Copy(file, target, true);
		}
	}
}
