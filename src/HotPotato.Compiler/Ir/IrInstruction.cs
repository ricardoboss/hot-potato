using System.Text.Json.Serialization;
using HotPotato.Compiler.Types;
using HotPotato.Syntax;

namespace HotPotato.Compiler.Ir;

[JsonDerivedType(typeof(NewString), nameof(NewString))]
[JsonDerivedType(typeof(ReleaseString), nameof(ReleaseString))]
[JsonDerivedType(typeof(CloneString), nameof(CloneString))]
[JsonDerivedType(typeof(StringByteLength), nameof(StringByteLength))]
[JsonDerivedType(typeof(StringEqual), nameof(StringEqual))]
[JsonDerivedType(typeof(NewList), nameof(NewList))]
[JsonDerivedType(typeof(AppendList), nameof(AppendList))]
[JsonDerivedType(typeof(ListLength), nameof(ListLength))]
[JsonDerivedType(typeof(ListGet), nameof(ListGet))]
[JsonDerivedType(typeof(ReleaseList), nameof(ReleaseList))]
[JsonDerivedType(typeof(BindCallback), nameof(BindCallback))]
[JsonDerivedType(typeof(TimerDeadline), nameof(TimerDeadline))]
[JsonDerivedType(typeof(DescribeComponent), nameof(DescribeComponent))]
[JsonDerivedType(typeof(DescribeConfigured), nameof(DescribeConfigured))]
[JsonDerivedType(typeof(DescribeKeyed), nameof(DescribeKeyed))]
[JsonDerivedType(typeof(EmitEvent), nameof(EmitEvent))]
[JsonDerivedType(typeof(ScheduleJob), nameof(ScheduleJob))]
[JsonDerivedType(typeof(ConnectEvent), nameof(ConnectEvent))]
[JsonDerivedType(typeof(LoadConfiguration), nameof(LoadConfiguration))]
[JsonDerivedType(typeof(ReadDescriptionConfiguration), nameof(ReadDescriptionConfiguration))]
[JsonDerivedType(typeof(ReleaseDescription), nameof(ReleaseDescription))]
[JsonDerivedType(typeof(Constant), nameof(Constant))]
[JsonDerivedType(typeof(LoadGlobal), nameof(LoadGlobal))]
[JsonDerivedType(typeof(LoadField), nameof(LoadField))]
[JsonDerivedType(typeof(StoreField), nameof(StoreField))]
[JsonDerivedType(typeof(Copy), nameof(Copy))]
[JsonDerivedType(typeof(CopyPacked), nameof(CopyPacked))]
[JsonDerivedType(typeof(IndexedCopy), nameof(IndexedCopy))]
[JsonDerivedType(typeof(Convert), nameof(Convert))]
[JsonDerivedType(typeof(Binary), nameof(Binary))]
[JsonDerivedType(typeof(Call), nameof(Call))]
public abstract record IrInstruction(SourceSpan Span)
{
	public abstract record StringOperation(SourceSpan Span) : IrInstruction(Span);

	public sealed record NewString(IrSlot Target, string Text, SourceSpan Span) : StringOperation(Span);

	public sealed record ReleaseString(IrSlot Value, SourceSpan Span) : StringOperation(Span);

	public sealed record CloneString(IrSlot Target, IrSlot Value, SourceSpan Span) : StringOperation(Span);

	public sealed record StringByteLength(IrSlot Target, IrSlot Value, SourceSpan Span) : StringOperation(Span);

	public sealed record StringEqual(IrSlot Target, IrSlot Left, IrSlot Right, bool Invert, SourceSpan Span)
		: StringOperation(Span);

	public abstract record ListOperation(IReadOnlyList<PrimitiveType> ElementLayout, SourceSpan Span)
		: IrInstruction(Span);

	public sealed record NewList(IrSlot Target, IReadOnlyList<PrimitiveType> ElementLayout, SourceSpan Span)
		: ListOperation(ElementLayout, Span);

	public sealed record AppendList(
		IrSlot List,
		IReadOnlyList<IrSlot> Values,
		IReadOnlyList<PrimitiveType> ElementLayout,
		SourceSpan Span) : ListOperation(ElementLayout, Span);

	public sealed record ListLength(
		IrSlot Target,
		IrSlot List,
		IReadOnlyList<PrimitiveType> ElementLayout,
		SourceSpan Span) : ListOperation(ElementLayout, Span);

	public sealed record ListGet(
		IReadOnlyList<IrSlot> Targets,
		IrSlot List,
		IrSlot Index,
		IReadOnlyList<PrimitiveType> ElementLayout,
		SourceSpan Span) : ListOperation(ElementLayout, Span);

	public sealed record ReleaseList(IrSlot List, IReadOnlyList<PrimitiveType> ElementLayout, SourceSpan Span)
		: ListOperation(ElementLayout, Span);

	public sealed record BindCallback(IrSlot Target, string Function, SourceSpan Span) : IrInstruction(Span);

	public sealed record TimerDeadline(IrSlot Target, IrSlot Tick, SourceSpan Span) : IrInstruction(Span);

	public sealed record DescribeComponent(IrSlot Target, string Component, SourceSpan Span) : IrInstruction(Span);

	public sealed record DescribeConfigured(
		IrSlot Target,
		string Component,
		IReadOnlyList<IrSlot> Values,
		SourceSpan Span)
		: IrInstruction(Span);

	public sealed record DescribeKeyed(
		IrSlot Target,
		string Component,
		IReadOnlyList<IrSlot> Values,
		string KeyType,
		IReadOnlyList<IrSlot> KeyValues,
		SourceSpan Span) : IrInstruction(Span);

	public sealed record EmitEvent(
		IrSlot Status,
		int Event,
		IReadOnlyList<IrSlot> Payload,
		SourceSpan Span) : IrInstruction(Span)
	{
		public IReadOnlyList<IrSlot> ReturnedHandles { get; init; } = [];
	}

	public sealed record ScheduleJob(
		IrSlot Status,
		string Function,
		IrSlot Rank,
		IReadOnlyList<IrSlot> Request,
		IReadOnlyList<(string Function, IrSlot Rank, EventPayloadAccess Access)> Completions,
		SourceSpan Span) : IrInstruction(Span)
	{
		public bool JobOnly { get; init; }
		public IrSlot? UtcDeadline { get; init; }

		public IReadOnlyList<IrSlot> ReturnedHandles { get; init; } = [];
	}

	public sealed record ConnectEvent(
		IrSlot Description,
		string Component,
		int Event,
		string Handler,
		IrSlot Rank,
		SourceSpan Span) : IrInstruction(Span)
	{
		public const int InitializationFailure = ushort.MaxValue;

		public bool IsInitializationFailure => Event == InitializationFailure;

		public EventPayloadAccess Access { get; init; }
	}

	public sealed record LoadConfiguration(IrSlot Target, IrField Field, SourceSpan Span) : IrInstruction(Span);

	public sealed record ReadDescriptionConfiguration(
		IrSlot Target,
		IrSlot Description,
		string Component,
		IrField Field,
		SourceSpan Span) : IrInstruction(Span);

	public sealed record ReleaseDescription(IrSlot Description, SourceSpan Span) : IrInstruction(Span);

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

	public sealed record IndexedCopy(
		IrSlot Array,
		IrSlot Element,
		IrSlot Index,
		int Length,
		int ElementSlots,
		IndexedAccess Access,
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
