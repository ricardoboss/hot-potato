using HotPotato.Syntax;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler;

public sealed record EditorDefinition(string Name, SourceText Source, AstNode Declaration, bool IsSdk)
{
	public SourceSpan Span => Declaration.Span;
	public string Signature => DeclarationText.Declaration(Source, Declaration);
	public string Markdown => DocumentationComment.Read(Source, Declaration);
}
