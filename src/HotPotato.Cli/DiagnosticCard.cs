using Spectre.Console;
using Spectre.Console.Rendering;

namespace HotPotato.Cli;

internal sealed class DiagnosticCard(
	IAnsiConsole console,
	string code,
	string message,
	string path,
	string color = "red")
{
	private readonly List<(string Plain, string Markup)> rows = [];

	public void Add(string plain, string markup)
	{
		rows.Add((plain, markup));
	}

	public void Write()
	{
		var preferred = Math.Max(message.GetCellWidth(),
			rows.Select(row => row.Plain.GetCellWidth()).DefaultIfEmpty().Max());
		var width = Math.Clamp(preferred, 12, Math.Max(12, console.Profile.Width - 4));
		var footer = path;
		while (footer.GetCellWidth() > width - 4 && footer.Length > 0)
			footer = footer[1..];

		if (footer != path)
			footer = "…" + footer;

		console.MarkupLine(
			$"[grey]╭─[/] [{color}]{Markup.Escape(code)}[/] " +
			$"[grey]{new string('─', Math.Max(0, width - code.GetCellWidth() - 1))}╮[/]");
		WriteWrapped(Markup.Escape(message), width);
		console.MarkupLine($"[grey]├{new string('─', width + 2)}┤[/]");
		foreach (var row in rows)
			WriteWrapped(row.Markup, width);

		console.MarkupLine(
			$"[grey]╰{new string('─', Math.Max(0, width - footer.GetCellWidth() - 1))}[/] " +
			$"[aqua]{Markup.Escape(footer)}[/] [grey]─╯[/]");
	}

	private void WriteWrapped(string markup, int width)
	{
		var renderable = (IRenderable)new Markup(markup);
		var options = RenderOptions.Create(console, console.Profile.Capabilities);
		var segments = renderable.Render(options, width);

		foreach (var line in Segment.SplitLines(segments))
		{
			var cellCount = Segment.CellCount(line);
			console.Markup("[grey]│[/] ");
			console.Write(new SegmentRow(line));
			console.MarkupLine($"{new string(' ', Math.Max(0, width - cellCount))} [grey]│[/]");
		}
	}
}
