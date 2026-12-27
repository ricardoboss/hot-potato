using System.Buffers;
using System.Globalization;
using System.Text;

namespace HotPotato.Syntax;

internal static class LiteralValidator
{
    internal static void Validate(SourceText source, IEnumerable<SyntaxToken> tokens, List<SyntaxDiagnostic> diagnostics)
    {
        foreach (var token in tokens.Where(token => token.Kind == "InterpolatedString"))
            InterpolationParser.Parse(token, diagnostics);

        foreach (var token in tokens.Where(token => token.Kind is "Character" or "String"))
        {
            var content = token.Text.AsSpan(1, token.Text.Length - 2);
            var count = 0;
            var valid = true;
            var offset = 0;
            while (offset < content.Length)
            {
                var remaining = content[offset..];
                if (remaining[0] == '\\')
                {
                    if (!TryEscape(remaining, out var length, out var message))
                    {
                        diagnostics.Add(new SyntaxDiagnostic("HP1004", message!,
                            source.Span(token.Span.Start + 1 + offset, length)));
                        valid = false;
                    }
                    offset += length;
                }
                else
                {
                    if (Rune.DecodeFromUtf16(remaining, out _, out var consumed) != OperationStatus.Done)
                    {
                        diagnostics.Add(new SyntaxDiagnostic("HP1004", "Literal contains an invalid Unicode scalar.",
                            source.Span(token.Span.Start + 1 + offset, 1)));
                        valid = false;
                        consumed = 1;
                    }
                    offset += consumed;
                }
                count++;
            }

            if (valid && token.Kind == "Character" && count != 1)
                diagnostics.Add(new SyntaxDiagnostic("HP1003", "Character literal must contain exactly one Unicode scalar value.", token.Span));
        }
    }

    internal static bool TryEscape(ReadOnlySpan<char> text, out int length, out string? message)
    {
        length = Math.Min(2, text.Length);
        message = null;
        if (text.Length < 2)
        {
            message = "Incomplete escape sequence.";
            return false;
        }

        var marker = text[1];
        if (marker is '\\' or '\'' or '"' or '0' or 'a' or 'b' or 'e' or 'f' or 'n' or 'r' or 't' or 'v')
            return true;

        var digits = marker switch { 'u' => 4, 'U' => 8, _ => 0 };
        if (digits == 0)
        {
            message = $"Unrecognized escape sequence '\\{marker}'.";
            return false;
        }

        length = Math.Min(2 + digits, text.Length);
        if (length != 2 + digits || !uint.TryParse(text.Slice(2, digits),
                NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var scalar))
        {
            message = $"Unicode escape '\\{marker}' requires exactly {digits} hexadecimal digits.";
            return false;
        }
        if (scalar > 0x10ffff || !Rune.IsValid((int)scalar))
        {
            message = "Unicode escape must designate a valid Unicode scalar.";
            return false;
        }
        return true;
    }
}
