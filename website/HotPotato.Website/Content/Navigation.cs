using System.Text;

namespace HotPotato.Website.Content;

internal static class Navigation
{
	public static IReadOnlyList<Section> Sections { get; } =
	[
		new("Index", ["index"]),
		new("Getting started",
		[
			"getting-started/install",
			"getting-started/first-program",
			"getting-started/device",
			"getting-started/projects"
		]),
		new("Tutorials", [],
		[
			new("Fibonacci",
			[
				"tutorials/fibonacci",
				"tutorials/fibonacci/base",
				"tutorials/fibonacci/loop",
				"tutorials/fibonacci/limits",
			]),
			new("Numeric ranges",
			[
				"tutorials/scalars",
				"tutorials/scalars/add",
				"tutorials/scalars/convert",
				"tutorials/scalars/fault",
			]),
			new("USB development",
			[
				"tutorials/device-loop",
				"tutorials/device-loop/upload",
				"tutorials/device-loop/watch",
				"tutorials/device-loop/failure",
			]),
			new("Timers",
			[
				"tutorials/timers",
				"tutorials/timers/counter",
				"tutorials/timers/periodic",
				"tutorials/timers/once",
			]),
			new("Events",
			[
				"tutorials/events",
				"tutorials/events/connect",
				"tutorials/events/rank",
				"tutorials/events/rewire",
				"tutorials/events/ownership",
			]),
			new("Native jobs",
			[
				"tutorials/jobs",
				"tutorials/jobs/submit",
				"tutorials/jobs/failure",
				"tutorials/jobs/deadline",
			]),
			new("HTTP",
			[
				"tutorials/http",
				"tutorials/http/wifi",
				"tutorials/http/get",
				"tutorials/http/periodic",
				"tutorials/http/post",
			]),
			new("E-paper display",
			[
				"tutorials/display",
				"tutorials/display/canvas",
				"tutorials/display/draw",
				"tutorials/display/present",
				"tutorials/display/refresh",
				"tutorials/display/button",
			]),
			new("Clock",
			[
				"tutorials/clock",
				"tutorials/clock/sync",
				"tutorials/clock/offset",
				"tutorials/clock/display",
			]),
			new("Embedded patterns",
			[
				"tutorials/embedded",
			]),
		]),
		new("Language",
		[
			"language/tour",
			"language/numbers",
			"language/types",
			"language/ownership",
			"language/generics-errors",
			"language/effects",
			"language/style",
			"language/documentation",
		]),
		new("Tools", ["tools/playground"]),
		new("CLI reference",
		[
			"tools/cli",
			"tools/cli/new",
			"tools/cli/compile",
			"tools/cli/build",
			"tools/cli/restore",
			"tools/cli/package",
			"tools/cli/run",
			"tools/cli/device",
			"tools/cli/upload",
			"tools/cli/install",
			"tools/cli/watch",
			"tools/cli/invoke",
			"tools/cli/format",
			"tools/cli/lsp",
			"tools/cli/dev",
		]),
		new("Architecture", ["architecture/compiler", "architecture/runtime", "architecture/deployment"]),
		new("Reference", ["reference/errors", "reference/status", "reference/build-from-source"]),
	];

	public static string IndexMarkdown(IReadOnlyDictionary<string, Article> articles)
	{
		var markdown = new StringBuilder("""
			---
			title: Index
			description: Every documentation article, grouped by section.
			---

			""");
		foreach (var section in Sections.Where(section => !section.Pages.Contains("index")))
			AppendSection(section, articles, markdown, 2);

		return markdown.ToString();
	}

	private static void AppendSection(
		Section section,
		IReadOnlyDictionary<string, Article> articles,
		StringBuilder markdown,
		int level)
	{
		_ = markdown.Append('#', level).Append(' ').AppendLine(section.Title).AppendLine();
		foreach (var slug in section.Pages)
			_ = markdown.Append("- [").Append(articles[slug].Title).Append("](/").Append(slug).AppendLine("/)");

		_ = markdown.AppendLine();
		foreach (var child in section.Children ?? [])
			AppendSection(child, articles, markdown, level + 1);
	}
}
