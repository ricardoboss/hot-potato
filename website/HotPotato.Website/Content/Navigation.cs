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
		new("Tutorials",
		[
			"tutorials/fibonacci",
			"tutorials/scalars",
			"tutorials/device-loop",
			"tutorials/timers",
			"tutorials/events",
			"tutorials/jobs",
			"tutorials/http",
			"tutorials/display",
			"tutorials/clock",
			"tutorials/embedded",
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
		new("Tools", ["tools/cli", "playground"]),
		new("Architecture", ["architecture/compiler", "architecture/runtime", "architecture/deployment"]),
		new("Reference", ["reference/sdk", "reference/errors", "reference/status", "reference/build-from-source"]),
	];
}
