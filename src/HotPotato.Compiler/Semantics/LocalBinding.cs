using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed class LocalBinding(
	string name,
	BoundValue value,
	AstNode declaration,
	bool immutable,
	bool parameter = false)
{
	public string Name { get; } = name;

	public BoundValue Value { get; } = value;

	public AstNode Declaration { get; } = declaration;

	public bool Immutable { get; } = immutable;

	public bool Parameter { get; } = parameter;

	public bool Read
	{
		get;
		set;
	}
}
