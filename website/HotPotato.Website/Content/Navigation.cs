using System.Text;

namespace HotPotato.Website.Content;

internal static class Navigation
{
	public static IReadOnlyList<Section> Sections { get; } =
	[
		new("Getting started",
		[
			"getting-started/install",
			"getting-started/first-program",
			"getting-started/device",
			"getting-started/projects"
		]),
		new("Language",
		[
			"language/tour",
			"language/numbers",
			"language/types",
			"language/ownership",
			"language/generics-errors",
			"language/style",
			"language/documentation",
		],
		[
			new("Function effects",
			[
				"language/effects",
				"language/effects/pure",
				"language/effects/read-only",
				"language/effects/no-alloc",
				"language/effects/may-block",
			]),
		]),
		new("Tools", ["tools/playground"],
		[
			new("Editors", ["tools/editors/zed", "tools/editors/vscode"]),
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
			title: Overview
			description: Every documentation article, grouped by section.
			---

			""");
		foreach (var section in Sections)
			AppendSection(section, articles, markdown, 0);

		return markdown.ToString();
	}

	private static void AppendSection(
		Section section,
		IReadOnlyDictionary<string, Article> articles,
		StringBuilder markdown,
		int level)
	{
		_ = markdown.Append(' ', level * 2).Append("- **").Append(section.Title).AppendLine("**");
		foreach (var slug in section.Pages)
			_ = markdown.Append(' ', (level + 1) * 2).Append("- [")
				.Append(articles[slug].Title).Append("](/").Append(slug).AppendLine("/)");

		foreach (var child in section.Children ?? [])
			AppendSection(child, articles, markdown, level + 1);
	}
}
