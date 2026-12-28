using HotPotato.Grammar;

namespace HotPotato.Syntax;

/// <summary>A grammar-level syntax tree node: either a rule or a terminal token.</summary>
public sealed record SyntaxNode(
	SyntaxRuleKind? RuleKind,
	SourceSpan Span,
	IReadOnlyList<SyntaxNode> Children,
	SyntaxToken? Token = null,
	bool IsError = false);
