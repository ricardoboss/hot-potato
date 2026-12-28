using HotPotato.Syntax;

namespace HotPotato.Compiler.Ir;

public abstract record IrInstruction(SourceSpan Span)
{
	public sealed record BindCallback(IrSlot Target, string Function, SourceSpan Span) : IrInstruction(Span);

	public sealed record TimerDeadline(IrSlot Target, IrSlot Tick, SourceSpan Span) : IrInstruction(Span);

	public sealed record DescribeComponent(IrSlot Target, string Component, SourceSpan Span) : IrInstruction(Span);

	public sealed record Constant(IrSlot Target, ulong Bits, SourceSpan Span) : IrInstruction(Span);

	public sealed record LoadGlobal(IrSlot Target, string Name, SourceSpan Span) : IrInstruction(Span);

	public sealed record LoadField(IrSlot Target, IrField Field, SourceSpan Span) : IrInstruction(Span);

	public sealed record StoreField(IrField Field, IrSlot Source, SourceSpan Span) : IrInstruction(Span);

	public sealed record Copy(IrSlot Target, IrSlot Source, SourceSpan Span) : IrInstruction(Span);

	public sealed record CopyPacked(
		IrSlot Target,
		int TargetOffset,
		IrSlot Source,
		int SourceOffset,
		int ByteCount,
		SourceSpan Span) : IrInstruction(Span);

	public sealed record Convert(IrSlot Target, IrSlot Source, SourceSpan Span) : IrInstruction(Span);

	public sealed record Binary(IrSlot Target, BinaryOperator Operator, IrSlot Left, IrSlot Right, SourceSpan Span)
		: IrInstruction(Span);

	public sealed record Call(
		IReadOnlyList<IrSlot> Targets,
		string Function,
		IReadOnlyList<IrSlot> Arguments,
		SourceSpan Span) : IrInstruction(Span);
}
