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
		new("Tutorial: Fibonacci",
		[
			"tutorials/fibonacci",
			"tutorials/fibonacci/base",
			"tutorials/fibonacci/loop",
			"tutorials/fibonacci/limits",
		]),
		new("Tutorial: Numeric ranges",
		[
			"tutorials/scalars",
			"tutorials/scalars/add",
			"tutorials/scalars/convert",
			"tutorials/scalars/fault",
		]),
		new("Tutorial: USB development",
		[
			"tutorials/device-loop",
			"tutorials/device-loop/upload",
			"tutorials/device-loop/watch",
			"tutorials/device-loop/failure",
		]),
		new("Tutorial: Timers",
		[
			"tutorials/timers",
			"tutorials/timers/counter",
			"tutorials/timers/periodic",
			"tutorials/timers/once",
		]),
		new("Tutorial: Events",
		[
			"tutorials/events",
			"tutorials/events/connect",
			"tutorials/events/rank",
			"tutorials/events/rewire",
			"tutorials/events/ownership",
		]),
		new("Tutorial: Native jobs",
		[
			"tutorials/jobs",
			"tutorials/jobs/submit",
			"tutorials/jobs/failure",
			"tutorials/jobs/deadline",
		]),
		new("Tutorial: HTTP",
		[
			"tutorials/http",
			"tutorials/http/wifi",
			"tutorials/http/get",
			"tutorials/http/periodic",
			"tutorials/http/post",
		]),
		new("Tutorial: E-paper display",
		[
			"tutorials/display",
			"tutorials/display/canvas",
			"tutorials/display/draw",
			"tutorials/display/present",
			"tutorials/display/refresh",
			"tutorials/display/button",
		]),
		new("Tutorial: Clock",
		[
			"tutorials/clock",
			"tutorials/clock/sync",
			"tutorials/clock/offset",
			"tutorials/clock/display",
		]),
		new("Tutorial: Embedded patterns",
		[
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
