namespace HotPotato.Syntax;

/// <summary>Source offsets and lengths are UTF-16 code units; lines and columns are one-based.</summary>
public readonly record struct SourceSpan(int Start, int Length, int Line, int Column, string? Path = null);
