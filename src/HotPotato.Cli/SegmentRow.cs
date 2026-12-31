using Spectre.Console.Rendering;

namespace HotPotato.Cli;

internal sealed class SegmentRow(IReadOnlyList<Segment> segments) : Renderable
{
	protected override Measurement Measure(RenderOptions options, int maxWidth)
	{
		var width = Segment.CellCount(segments);

		return new(width, width);
	}

	protected override IEnumerable<Segment> Render(RenderOptions options, int maxWidth) => segments;
}
