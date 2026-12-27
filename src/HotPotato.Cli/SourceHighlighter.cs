using System.Text;
using HotPotato.Syntax;
using Spectre.Console;

namespace HotPotato.Cli;

internal static class SourceHighlighter
{
    public static string Render(TokenizationResult source)
    {
        var builder = new StringBuilder();
        var offset = 0;
        foreach (var token in source.Tokens.Where(token => token.Kind != "EOF"))
        {
            if (token.Span.Start > offset)
                builder.Append("[red]").Append(Markup.Escape(source.Source.Text[offset..token.Span.Start])).Append("[/]");
            var text = Markup.Escape(source.Source.Text.Substring(token.Span.Start, token.Span.Length));
            var color = Color(token);
            builder.Append(color is null ? text : $"[{color}]{text}[/]");
            offset = token.Span.Start + token.Span.Length;
        }

        if (offset < source.Source.Text.Length)
            builder.Append(Markup.Escape(source.Source.Text[offset..]));
        return builder.ToString();
    }

    private static string? Color(SyntaxToken token) => token.Kind switch
    {
        "LineComment" or "BlockComment" => "grey",
        "String" or "Character" or "InterpolatedString" => "green",
        "Number" => "yellow",
        "Identifier" or "Whitespace" => null,
        _ when token.Text.Length > 0 && char.IsLetter(token.Text[0]) => "blue",
        _ => "grey"
    };
}
