using System.Buffers;
using System.Text;
using Antlr4.Runtime;
using HotPotato.Grammar;

namespace HotPotato.Syntax;

internal static class InterpolationParser
{
    internal sealed record Part(string Kind, string Value, SourceSpan Span);

    internal static IReadOnlyList<Part> Parse(SyntaxToken token, List<SyntaxDiagnostic> diagnostics)
    {
        var content = token.Text.AsSpan(2, token.Text.Length - 3);
        List<Part> parts = [];
        var textStart = 0;
        var index = 0;
        while (index < content.Length)
        {
            var character = content[index];
            if (character == '\\')
            {
                if (!LiteralValidator.TryEscape(content[index..], out var length, out var message))
                    Report("HP1004", message!, index, length);
                index += length;
                continue;
            }

            if (character is '{' or '}' && index + 1 < content.Length && content[index + 1] == character)
            {
                index += 2;
                continue;
            }

            if (character == '}')
            {
                Report("HP1005", "Unescaped closing brace in interpolated string.", index, 1);
                index++;
                continue;
            }

            if (character == '{')
            {
                AddText(textStart, index);
                var remaining = content[(index + 1)..];
                var closing = remaining.IndexOf('}');
                if (closing < 0)
                {
                    Report("HP1005", "Unclosed interpolation.", index, content.Length - index);
                    return parts;
                }
                var name = remaining[..closing].Trim().ToString();
                if (IsIdentifier(name))
                    parts.Add(new Part("interpolationVariable", name, Span(index, closing + 2)));
                else
                    Report("HP1005", "Interpolation requires a single variable name.", index, closing + 2);
                index += closing + 2;
                textStart = index;
                continue;
            }

            if (Rune.DecodeFromUtf16(content[index..], out _, out var consumed) != OperationStatus.Done)
            {
                Report("HP1004", "Literal contains an invalid Unicode scalar.", index, 1);
                consumed = 1;
            }
            index += consumed;
        }

        AddText(textStart, content.Length);
        return parts;

        void AddText(int start, int end)
        {
            if (start < end)
                parts.Add(new Part("interpolationText", token.Text.Substring(2 + start, end - start), Span(start, end - start)));
        }

        SourceSpan Span(int start, int length) =>
            new(token.Span.Start + 2 + start, length, token.Span.Line, token.Span.Column + 2 + start);

        void Report(string code, string message, int start, int length) =>
            diagnostics.Add(new SyntaxDiagnostic(code, message, Span(start, length)));
    }

    private static bool IsIdentifier(string name)
    {
        if (name.Length == 0)
            return false;
        var lexer = new HotPotatoLexer(new AntlrInputStream(name));
        lexer.RemoveErrorListeners();
        var token = lexer.NextToken();
        return token.Type == HotPotatoLexer.Identifier && token.Text == name && lexer.NextToken().Type == TokenConstants.EOF;
    }
}
