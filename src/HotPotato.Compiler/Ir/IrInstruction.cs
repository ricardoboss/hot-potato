using System.Text.Json.Serialization;
using HotPotato.Compiler.Types;
using HotPotato.Syntax;

namespace HotPotato.Compiler.Ir;

[JsonDerivedType(typeof(IrInstruction.NewString), nameof(IrInstruction.NewString))]
[JsonDerivedType(typeof(IrInstruction.ReleaseString), nameof(IrInstruction.ReleaseString))]
[JsonDerivedType(typeof(IrInstruction.CloneString), nameof(IrInstruction.CloneString))]
[JsonDerivedType(typeof(IrInstruction.StringByteLength), nameof(IrInstruction.StringByteLength))]
[JsonDerivedType(typeof(IrInstruction.StringEqual), nameof(IrInstruction.StringEqual))]
[JsonDerivedType(typeof(IrInstruction.NewList), nameof(IrInstruction.NewList))]
[JsonDerivedType(typeof(IrInstruction.AppendList), nameof(IrInstruction.AppendList))]
[JsonDerivedType(typeof(IrInstruction.ListLength), nameof(IrInstruction.ListLength))]
[JsonDerivedType(typeof(IrInstruction.ListGet), nameof(IrInstruction.ListGet))]
[JsonDerivedType(typeof(IrInstruction.ReleaseList), nameof(IrInstruction.ReleaseList))]
[JsonDerivedType(typeof(IrInstruction.BindCallback), nameof(IrInstruction.BindCallback))]
[JsonDerivedType(typeof(IrInstruction.TimerDeadline), nameof(IrInstruction.TimerDeadline))]
[JsonDerivedType(typeof(IrInstruction.DescribeComponent), nameof(IrInstruction.DescribeComponent))]
[JsonDerivedType(typeof(IrInstruction.DescribeConfigured), nameof(IrInstruction.DescribeConfigured))]
[JsonDerivedType(typeof(IrInstruction.DescribeKeyed), nameof(IrInstruction.DescribeKeyed))]
[JsonDerivedType(typeof(IrInstruction.EmitEvent), nameof(IrInstruction.EmitEvent))]
[JsonDerivedType(typeof(IrInstruction.ScheduleJob), nameof(IrInstruction.ScheduleJob))]
[JsonDerivedType(typeof(IrInstruction.ConnectEvent), nameof(IrInstruction.ConnectEvent))]
[JsonDerivedType(typeof(IrInstruction.LoadConfiguration), nameof(IrInstruction.LoadConfiguration))]
[JsonDerivedType(typeof(IrInstruction.ReleaseDescription), nameof(IrInstruction.ReleaseDescription))]
[JsonDerivedType(typeof(IrInstruction.Constant), nameof(IrInstruction.Constant))]
[JsonDerivedType(typeof(IrInstruction.LoadGlobal), nameof(IrInstruction.LoadGlobal))]
[JsonDerivedType(typeof(IrInstruction.LoadField), nameof(IrInstruction.LoadField))]
[JsonDerivedType(typeof(IrInstruction.StoreField), nameof(IrInstruction.StoreField))]
[JsonDerivedType(typeof(IrInstruction.Copy), nameof(IrInstruction.Copy))]
[JsonDerivedType(typeof(IrInstruction.CopyPacked), nameof(IrInstruction.CopyPacked))]
[JsonDerivedType(typeof(IrInstruction.Convert), nameof(IrInstruction.Convert))]
[JsonDerivedType(typeof(IrInstruction.Binary), nameof(IrInstruction.Binary))]
[JsonDerivedType(typeof(IrInstruction.Call), nameof(IrInstruction.Call))]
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

	public sealed record Convert(IrSlot Target, IrSlot Source, SourceSpan Span) : IrInstruction(Span);

	public sealed record Binary(IrSlot Target, BinaryOperator Operator, IrSlot Left, IrSlot Right, SourceSpan Span)
		: IrInstruction(Span);

	public sealed record Call(
		IReadOnlyList<IrSlot> Targets,
		string Function,
		IReadOnlyList<IrSlot> Arguments,
		SourceSpan Span) : IrInstruction(Span);
}
