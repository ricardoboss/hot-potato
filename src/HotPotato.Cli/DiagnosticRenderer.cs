using HotPotato.Syntax;
using Spectre.Console;

namespace HotPotato.Cli;

internal static class DiagnosticRenderer
{
    public static void Write(IAnsiConsole console, SourceText source, SyntaxDiagnostic diagnostic)
    {
        var span = diagnostic.Span;
        var lineStart = span.Start - span.Column + 1;
        var end = source.Text.IndexOf('\n', lineStart);
        if (end < 0)
            end = source.Text.Length;
        var line = source.Text[lineStart..end].TrimEnd('\r');
        var marker = new string(' ', span.Column - 1) + new string('^', Math.Max(1, Math.Min(span.Length, Math.Max(1, line.Length - span.Column + 1))));
        var location = $"{source.Path ?? "<source>"}:{span.Line}:{span.Column}";
        var content = new Markup($"{Markup.Escape(location)}\n[red]{Markup.Escape(diagnostic.Message)}[/]\n{Markup.Escape(line)}\n[red]{marker}[/]");
        console.Write(new Panel(content).Header($"[red]{Markup.Escape(diagnostic.Code)}[/]"));
    }
}
