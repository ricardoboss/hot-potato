using System.Buffers;
using System.Text;

namespace HotPotato.Syntax;

internal static class CharacterLiteralValidator
{
    internal static void Validate(IEnumerable<SyntaxToken> tokens, List<SyntaxDiagnostic> diagnostics)
    {
        foreach (var token in tokens.Where(token => token.Kind == "Character"))
        {
            var value = token.Text.AsSpan(1, token.Text.Length - 2);

            // Escape sequences need their own grammar and validation rules.
            // Direct literals must already represent exactly one Unicode scalar.
            if (value.Contains('\\'))
                continue;

            if (Rune.DecodeFromUtf16(value, out _, out var consumed) != OperationStatus.Done || consumed != value.Length)
                diagnostics.Add(new SyntaxDiagnostic("HP1003", "Character literal must contain exactly one Unicode scalar value.", token.Span));
        }
    }
}
