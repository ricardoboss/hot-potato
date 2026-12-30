using System.Text.Json;
using System.Text.RegularExpressions;
using HotPotato.Website.Components;
using HotPotato.Website.Content;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace HotPotato.Website.Build;

internal static class SiteBuilder
{
	public static async Task<string> Build(string website, bool check)
	{
		var repository = Path.GetFullPath(Path.Combine(website, ".."));
		var client = Path.Combine(website, "HotPotato.Playground");
		var output = Path.Combine(website, "HotPotato.Website", "bin", "site");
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
		PrepareOutput(output);
		CopyTree(published, output, true);
		CopyTree(Path.Combine(website, "assets"), output);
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

		using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
		await using var html = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

		var content = Path.Combine(website, "content");
		var articles = new Dictionary<string, Article>(StringComparer.Ordinal);

		foreach (var file in Directory.GetFiles(content, "*.md", SearchOption.AllDirectories))
		{
			var article = await ArticleReader.Read(content, file, html);
			articles.Add(article.Slug, article);
		}

		var reference = await ArticleReader.ReadText("reference/sdk", SdkReference.Markdown(repository), html);
		articles.Add(reference.Slug, reference);

		var slugs = Navigation.Sections.SelectMany(section => section.Slugs).ToHashSet(StringComparer.Ordinal);

		if (!slugs.SetEquals(articles.Keys))
			throw new InvalidOperationException("Navigation must contain each article exactly once.");

		if (check)
			await SampleChecker.Check(repository, articles.Values);

		foreach (var article in articles.Values.Cast<Article?>().Append(null))
		{
			var target = article is null ? output : Path.Combine(output, article.Slug);
			Directory.CreateDirectory(target);

			var rendered = await html.Dispatcher.InvokeAsync(async () =>
			{
				var parameters = ParameterView.FromDictionary(new Dictionary<string, object?>
				{
					[nameof(DocumentPage.Page)] = article,
					[nameof(DocumentPage.Articles)] = articles,
					[nameof(DocumentPage.BlazorScript)] = "/" + script.TrimStart('/'),
				});
				var component = await html.RenderComponentAsync<DocumentPage>(parameters);

				return component.ToHtmlString();
			});
			await File.WriteAllTextAsync(Path.Combine(target, "index.html"), rendered);
		}

		await File.WriteAllTextAsync(Path.Combine(output, "search.json"),
			JsonSerializer.Serialize(articles.Values.Where(article => article.Slug is "reference/errors" or "reference/sdk")
				.SelectMany(article => article.Headings.Select(heading => new
				{
					title = heading.Title,
					description = article.Title,
					url = "/" + article.Slug + "/#" + heading.Id,
					text = heading.Title,
				}))
				.Concat(articles.Values.Select(article => new
				{
					title = article.Title,
					description = article.Description,
					url = "/" + article.Slug + "/",
					text = article.Markdown,
				}))));

		return output;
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
