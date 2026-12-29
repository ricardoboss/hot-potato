using HotPotato.Syntax;
using Spectre.Console;

namespace HotPotato.Cli;

internal static class DiagnosticRenderer
{
	public static void Write(IAnsiConsole console, SourceText source, SyntaxDiagnostic diagnostic)
	{
		var span = source.Span(diagnostic.Span.Start, diagnostic.Span.Length);
		var last = source.Span(span.Start + Math.Max(0, span.Length - 1), 0);
		var lines = source.Text.Split('\n');
		var firstLine = Math.Max(1, span.Line - 1);
		var lastLine = Math.Min(lines.Length, last.Line + 1);
		var digits = lastLine.ToString().Length;
		var codeWidth = Math.Max(1, console.Profile.Width - digits - 12);
		var color = diagnostic.IsWarning ? "yellow" : "red";
		var code = diagnostic.IsWarning ? $"warning {diagnostic.Code}" : diagnostic.Code;
		var card = new DiagnosticCard(console, code, diagnostic.Message, source.Path ?? "<source>", color);
		var highlighter = new HotPotatoParserService().Tokenize(source.Text, source.Path);
		var offset = source.SpanAt(firstLine, 1, 0).Start;

		for (var number = firstLine; number <= lastLine; number++)
		{
			var line = lines[number - 1].TrimEnd('\r');
			var active = number >= span.Line && number <= last.Line;
			var multiline = span.Line != last.Line;
			var start = Math.Clamp(span.Start - offset, 0, line.Length);
			var end = Math.Clamp(span.Start + span.Length - offset, start, line.Length);

			foreach (var (chunkStart, chunkLength) in Chunks(line, codeWidth))
			{
				var chunkEnd = chunkStart + chunkLength;
				var firstChunk = chunkStart == 0;
				var lastChunk = chunkEnd == line.Length;
				var gutter = !active ? " " :
					!multiline ? firstChunk ? "▶" : " " :
					number == span.Line && firstChunk ? "╭" :
					number == last.Line && lastChunk ? "╰" : "│";
				var label = firstChunk ? number.ToString().PadLeft(digits) : new string(' ', digits);
				var prefix = $" {gutter} {label} │ ";
				var expanded = ExpandTabs(line[chunkStart..chunkEnd]);
				var colored = SourceHighlighter.RenderRange(highlighter, offset + chunkStart, chunkLength);
				card.Add(prefix + expanded, $" [{color}]{gutter}[/] [grey]{label} │[/] " + colored);

				var point = start == end;
				var marked = active &&
				             !multiline &&
				             (point
					             ? start >= chunkStart && (start < chunkEnd || lastChunk)
					             : start < chunkEnd && end > chunkStart);

				if (!marked)
					continue;

				var localStart = Math.Max(start, chunkStart);
				var localEnd = Math.Min(end, chunkEnd);
				var column = ExpandTabs(line[chunkStart..localStart]).GetCellWidth();
				var length = Math.Max(1, ExpandTabs(line[localStart..localEnd]).GetCellWidth());
				var marker = Marker(length,
					number == span.Line && localStart == start,
					number == last.Line && localEnd == end);
				var padding = new string(' ', column);
				var margin = new string(' ', digits);
				card.Add($"   {margin} │ {padding}{marker}", $"   [grey]{margin} │[/] {padding}[{color}]{marker}[/]");
			}

			offset += lines[number - 1].Length + 1;
		}

		card.Write();
	}

	private static IEnumerable<(int Start, int Length)> Chunks(string line, int width)
	{
		var start = 0;
		var cells = 0;

		for (var index = 0; index < line.Length;)
		{
			var length = char.IsSurrogatePair(line, index) ? 2 : 1;
			var next = ExpandTabs(line.Substring(index, length)).GetCellWidth();

			if (index > start && cells + next > width)
			{
				yield return (start, index - start);
				start = index;
				cells = 0;
			}

			index += length;
			cells += next;
		}

		yield return (start, line.Length - start);
	}

	private static string Marker(int length, bool first, bool last)
	{
		if (length == 1 && first && last)
			return "▲";

		if (length == 1)
			return first ? "╰" : last ? "╯" : "─";

		return (first ? "╰" : "─") + new string('─', length - 2) + (last ? "╯" : "─");
	}

	internal static string ExpandTabs(string text) => text.Replace("\t", "    ");
}
