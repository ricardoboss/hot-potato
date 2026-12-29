using System.Text.Json.Serialization;
using HotPotato.Syntax;

namespace HotPotato.Compiler.Ir;

[JsonDerivedType(typeof(IrTerminator.Jump), nameof(IrTerminator.Jump))]
[JsonDerivedType(typeof(IrTerminator.Branch), nameof(IrTerminator.Branch))]
[JsonDerivedType(typeof(IrTerminator.Return), nameof(IrTerminator.Return))]
public abstract record IrTerminator(SourceSpan Span)
{
	public sealed record Jump(int Target, SourceSpan Span) : IrTerminator(Span);

	public sealed record Branch(IrSlot Condition, int TrueTarget, int FalseTarget, SourceSpan Span)
		: IrTerminator(Span);

	public sealed record Return(IReadOnlyList<IrSlot> Values, SourceSpan Span) : IrTerminator(Span);
}
