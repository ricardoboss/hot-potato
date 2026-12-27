using HotPotato.Syntax;

namespace HotPotato.Compiler.Semantics;

internal sealed class ConstantEvaluationException(string message, SourceSpan span) : Exception(message)
{
	public SourceSpan Span { get; } = span;
}
