namespace HotPotato.Syntax;

public sealed class SourceText
{
    private readonly int[] lineStarts;

    public SourceText(string text, string? path = null)
    {
        Text = text;
        Path = path;
        List<int> starts = [0];
        for (var index = 0; index < text.Length; index++)
            if (text[index] == '\n')
                starts.Add(index + 1);
        lineStarts = starts.ToArray();
    }

    public string Text { get; }
    public string? Path { get; }

    public SourceSpan Span(int start, int length)
    {
        start = Math.Clamp(start, 0, Text.Length);
        length = Math.Clamp(length, 0, Text.Length - start);
        var line = Array.BinarySearch(lineStarts, start);
        if (line < 0)
            line = ~line - 1;
        return new SourceSpan(start, length, line + 1, start - lineStarts[line] + 1);
    }

    public SourceSpan SpanAt(int line, int column, int length = 1)
    {
        var index = Math.Clamp(line - 1, 0, lineStarts.Length - 1);
        return Span(lineStarts[index] + Math.Max(0, column - 1), length);
    }
}
