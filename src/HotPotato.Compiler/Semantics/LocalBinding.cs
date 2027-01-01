using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed class LocalBinding(
	string name,
	BoundValue value,
	AstNode declaration,
	bool immutable,
	bool parameter = false,
	ParameterAccess access = ParameterAccess.Copy)
{
	public string Name { get; } = name;

	public BoundValue Value { get; } = value;

	public AstNode Declaration { get; } = declaration;

	public bool Immutable { get; } = immutable;

	public bool Parameter { get; } = parameter;

	public ParameterAccess Access { get; } = access;

	public bool OwnsValue => Value.Type.IsOwned && Access is ParameterAccess.Copy or ParameterAccess.Move;

	public bool Moved { get; set; }
	public HashSet<int> MovedSlots { get; } = [];
	public HashSet<string> MovedProjections { get; } = new(StringComparer.Ordinal);

	public bool Read
	{
		get;
		set;
	}
}
