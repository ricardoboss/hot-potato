using System.Buffers.Binary;
using HotPotato.Compiler.Ir;
using HotPotato.Compiler.Types;
using HotPotato.Syntax;

namespace HotPotato.Compiler.Semantics;

/// <summary>Evaluate pure compile-time initializers in typed IR on the development host.</summary>
internal sealed class ConstantEvaluator(
	IReadOnlyList<IrFunction> functions,
	IReadOnlyDictionary<string, IrFunction> initializers,
	IReadOnlyDictionary<string, IReadOnlyList<string>>? compositeOutputs = null)
{
	private const int InstructionBudget = 100_000;
	private const int CallDepthLimit = 128;
	private readonly Dictionary<string, IrFunction> callable =
		functions.ToDictionary(f => f.Name, StringComparer.Ordinal);
	private readonly Dictionary<string, string> initializerSources = initializers.Keys
		.SelectMany(name => (compositeOutputs?.GetValueOrDefault(name) ?? [name])
			.Select(output => (output, name)))
		.ToDictionary(pair => pair.output, pair => pair.name, StringComparer.Ordinal);
	private readonly Dictionary<string, IrGlobal> values = new(StringComparer.Ordinal);
	private readonly HashSet<string> evaluating = new(StringComparer.Ordinal);
	private int remaining;

	public IReadOnlyList<IrGlobal> Evaluate(List<SyntaxDiagnostic> diagnostics)
	{
		foreach (var (name, initializer) in initializers)
		{
			remaining = InstructionBudget;

			try
			{
				EvaluateInitializer(name, initializer.Span, 0);
			}
			catch (ConstantEvaluationException exception)
			{
				diagnostics.Add(new("HP2011", exception.Message, exception.Span));
			}
		}

		return [.. values.Values];
	}

	private IrGlobal GetGlobal(string name, SourceSpan span, int depth)
	{
		if (values.TryGetValue(name, out var value))
			return value;

		EvaluateInitializer(initializerSources[name], span, depth);

		return values[name];
	}

	private void EvaluateInitializer(string name, SourceSpan span, int depth)
	{
		var names = compositeOutputs?.GetValueOrDefault(name) ?? [name];

		if (names.All(values.ContainsKey))
			return;

		if (!evaluating.Add(name))
			throw new ConstantEvaluationException($"Constant '{name}' has a cyclic initializer.", span);

		try
		{
			var initializer = initializers[name];
			var bits = Execute(initializer, [], depth + 1);
			for (var index = 0; index < names.Count; index++)
				values.Add(names[index], new(names[index], initializer.ReturnLayout[index], bits[index]));
		}
		finally
		{
			_ = evaluating.Remove(name);
		}
	}

	private IReadOnlyList<ulong> Execute(IrFunction function, IReadOnlyList<ulong> arguments, int depth)
	{
		if (depth > CallDepthLimit)
			throw new ConstantEvaluationException("Compile-time call depth limit exceeded.", function.Span);

		var frame = new ulong[function.Slots.Count];
		for (var i = 0; i < arguments.Count; i++)
			frame[function.Parameters[i].Index] = arguments[i];

		var blockId = 0;

		while (true)
		{
			var block = function.Blocks[blockId];

			foreach (var instruction in block.Instructions)
			{
				Spend(instruction.Span);
				ExecuteInstruction(instruction, frame, function.Slots, depth);
			}

			Spend(block.Terminator.Span);

			switch (block.Terminator)
			{
				case IrTerminator.Jump jump:
					blockId = jump.Target;

					break;
				case IrTerminator.Branch branch:
					blockId = frame[branch.Condition.Index] != 0 ? branch.TrueTarget : branch.FalseTarget;

					break;
				case IrTerminator.Return ret:
					return [.. ret.Values.Select(slot => frame[slot.Index])];
				default:
					throw new InvalidOperationException("Unknown IR terminator.");
			}
		}
	}

	private void ExecuteInstruction(IrInstruction instruction, ulong[] frame, IReadOnlyList<IrSlot> slots, int depth)
	{
		try
		{
			switch (instruction)
			{
				case IrInstruction.Constant constant:
					frame[constant.Target.Index] = constant.Bits;

					break;
				case IrInstruction.LoadGlobal global:
					frame[global.Target.Index] = GetGlobal(global.Name, global.Span, depth).Bits;

					break;
				case IrInstruction.Copy copy:
					frame[copy.Target.Index] = frame[copy.Source.Index];

					break;
				case IrInstruction.CopyPacked copy:
					CopyPacked(copy, frame, slots);

					break;
				case IrInstruction.IndexedCopy indexed:
					var position = frame[indexed.Index.Index];
					if (position >= (ulong)indexed.Length)
						throw new ConstantEvaluationException("Fixed array index is out of bounds.", indexed.Span);

					var selected = indexed.Array.Index + (int)position * indexed.ElementSlots;
					Array.Copy(frame, indexed.Access == IndexedAccess.Store ? indexed.Element.Index : selected,
						frame, indexed.Access == IndexedAccess.Store ? selected : indexed.Element.Index, indexed.ElementSlots);

					break;
				case IrInstruction.Convert conversion:
					frame[conversion.Target.Index] = IntegerValue.Encode(conversion.Target.Type,
						IntegerValue.Decode(conversion.Source.Type, frame[conversion.Source.Index]));

					break;
				case IrInstruction.Binary binary:
					var left = IntegerValue.Decode(binary.Left.Type, frame[binary.Left.Index]);
					var right = IntegerValue.Decode(binary.Right.Type, frame[binary.Right.Index]);
					frame[binary.Target.Index] = IntegerValue.Encode(binary.Target.Type,
						IntegerValue.Calculate(binary.Operator, left, right, binary.Left.Type));

					break;
				case IrInstruction.StringOperation text:
					throw new ConstantEvaluationException("Owned strings require runtime storage.", text.Span);
				case IrInstruction.ListOperation list:
					throw new ConstantEvaluationException("Owned lists require runtime storage.", list.Span);
				case IrInstruction.BindCallback callback:
					throw new ConstantEvaluationException("Callbacks require a live component.", callback.Span);
				case IrInstruction.TimerDeadline deadline:
					throw new ConstantEvaluationException(
						"Timer ticks are available only during event dispatch.",
						deadline.Span);
				case IrInstruction.ReleaseDescription release:
					throw new ConstantEvaluationException("Descriptions require runtime storage.", release.Span);
				case IrInstruction.EmitEvent emission:
					throw new ConstantEvaluationException("Event emission requires a live component.", emission.Span);
				case IrInstruction.ScheduleJob job:
					throw new ConstantEvaluationException("Job scheduling requires a live component.", job.Span);
				case IrInstruction.ConnectEvent connection:
					throw new ConstantEvaluationException("Event connections require a live component.",
						connection.Span);
				case IrInstruction.DescribeKeyed keyed:
					throw new ConstantEvaluationException("Keyed descriptions require runtime storage.", keyed.Span);
				case IrInstruction.DescribeConfigured configured:
					throw new ConstantEvaluationException(
						"Configured descriptions require runtime storage.",
						configured.Span);
				case IrInstruction.ReadDescriptionConfiguration snapshot:
					throw new ConstantEvaluationException("Descriptions require runtime storage.", snapshot.Span);
				case IrInstruction.LoadConfiguration configuration:
					throw new ConstantEvaluationException(
						"Configuration requires a live component.",
						configuration.Span);
				case IrInstruction.DescribeComponent description:
					throw new ConstantEvaluationException(
						"Component descriptions cannot be evaluated as scalar constants.",
						description.Span);
				case IrInstruction.Call call:
					var callee = callable[call.Function];

					if (callee.ExternalEffects is not null)
						throw new ConstantEvaluationException("External functions cannot be evaluated at compile time.",
							call.Span);

					var result = Execute(callee,
						[.. call.Arguments.Select(argument => frame[argument.Index])],
						depth + 1);

					if (call.Targets.Count != result.Count)
						throw new InvalidOperationException("Call result layout does not match.");

					for (var i = 0; i < result.Count; i++)
						frame[call.Targets[i].Index] = result[i];

					break;
				default:
					throw new InvalidOperationException("Unknown IR instruction.");
			}
		}
		catch (ArithmeticException exception)
		{
			throw new ConstantEvaluationException($"Compile-time evaluation failed: {exception.Message}",
				instruction.Span);
		}
	}

	private static void CopyPacked(IrInstruction.CopyPacked copy, ulong[] frame, IReadOnlyList<IrSlot> slots)
	{
		var offsets = new int[slots.Count + 1];
		for (var i = 0; i < slots.Count; i++)
			offsets[i + 1] = checked(offsets[i] + slots[i].Type.StorageWidth());

		var bytes = new byte[offsets[^1]];
		Span<byte> word = stackalloc byte[8];

		for (var i = 0; i < slots.Count; i++)
		{
			BinaryPrimitives.WriteUInt64LittleEndian(word, frame[i]);
			word[..slots[i].Type.StorageWidth()].CopyTo(bytes.AsSpan(offsets[i]));
		}

		bytes.AsSpan(offsets[copy.Source.Index] + copy.SourceOffset, copy.ByteCount)
			.CopyTo(bytes.AsSpan(offsets[copy.Target.Index] + copy.TargetOffset, copy.ByteCount));

		for (var i = 0; i < slots.Count; i++)
		{
			var value = bytes.AsSpan(offsets[i], slots[i].Type.StorageWidth());
			word.Fill(slots[i].Type.IsSigned() && (value[^1] & 0x80) != 0 ? (byte)0xff : (byte)0);
			value.CopyTo(word);
			frame[i] = BinaryPrimitives.ReadUInt64LittleEndian(word);
		}
	}

	private void Spend(SourceSpan span)
	{
		if (--remaining < 0)
			throw new ConstantEvaluationException("Compile-time instruction budget exceeded.", span);
	}
}
