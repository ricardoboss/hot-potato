using HotPotato.Grammar;

namespace HotPotato.Syntax;

public static class SyntaxKindNames
{
	extension(SyntaxRuleKind kind)
	{
		public string DisplayName() => HotPotatoParser.ruleNames[(int)kind];
	}

	extension(SyntaxTokenKind kind)
	{
		public string DisplayName() => kind == SyntaxTokenKind.Eof
			? "EOF"
			: HotPotatoLexer.DefaultVocabulary.GetDisplayName((int)kind);
	}
}
