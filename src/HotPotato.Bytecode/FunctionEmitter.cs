using HotPotato.Compiler.Ir;
using HotPotato.Compiler.Types;

namespace HotPotato.Bytecode;

internal sealed class FunctionEmitter(
	BinaryWriter writer,
	IReadOnlyDictionary<string, int> functions,
	IReadOnlyDictionary<string, IrGlobal> globals,
	IReadOnlyDictionary<string, int> components,
	IReadOnlyList<IReadOnlyList<PrimitiveType>> layouts,
	IReadOnlyDictionary<string, int> keys,
	int functionIndex,
	List<BytecodeSourceLocation> sourceMap,
	bool debug)
{
	private readonly Dictionary<int, uint> blockOffsets = [];
	private readonly List<(long Position, int Block)> jumps = [];

	public void Emit(IrFunction function)
	{
		if (function.EntryPoint)
			Write(debug ? Opcode.EntryPoint : Opcode.ReleaseEntryPoint);
		else if (function.Initializer is { } initializer)
		{
			Write(Opcode.Initialize);
			writer.Write((byte)initializer.Tag.StorageWidth());
			WriteName(initializer.ErrorType);
			writer.Write(checked((ushort)initializer.Cases.Count));
			foreach (var name in initializer.Cases)
				WriteName(name);
		}
		else if (function.ConfigurationChanged)
			Write(Opcode.ConfigurationChanged);
		else if (function.ChildDescriptions)
			Write(Opcode.ChildDescriptions);
		else if (debug && function.DebugCallable)
			Write(Opcode.DebugCallable);
		else if (function.MayBlock)
			Write(Opcode.MayBlock);

		foreach (var block in function.Blocks)
		{
			blockOffsets.Add(block.Id, checked((uint)writer.BaseStream.Position));

			foreach (var instruction in block.Instructions)
			{
				sourceMap.Add(new(functionIndex, checked((int)writer.BaseStream.Position), instruction.Span));
				EmitInstruction(instruction);
			}

			sourceMap.Add(new(functionIndex, checked((int)writer.BaseStream.Position), block.Terminator.Span));
			EmitTerminator(block.Terminator);
		}

		var end = writer.BaseStream.Position;

		foreach (var jump in jumps)
		{
			writer.BaseStream.Position = jump.Position;
			writer.Write(blockOffsets[jump.Block]);
		}

		writer.BaseStream.Position = end;
	}

	private void WriteName(string name)
	{
		var bytes = System.Text.Encoding.UTF8.GetBytes(name);
		writer.Write(checked((ushort)bytes.Length));
		writer.Write(bytes);
	}

	private void WriteListOperation(Opcode opcode, IrInstruction.ListOperation operation)
	{
		Write(opcode);

		for (var index = 0; index < layouts.Count; index++)
			if (layouts[index].SequenceEqual(operation.ElementLayout))
			{
				writer.Write(checked((ushort)index));

				return;
			}

		throw new InvalidOperationException("Unknown list element layout.");
	}

	private void EmitInstruction(IrInstruction instruction)
	{
		switch (instruction)
		{
			case IrInstruction.NewString create:
				Write(Opcode.StringNew);
				var bytes = System.Text.Encoding.UTF8.GetBytes(create.Text);
				writer.Write(checked((ushort)bytes.Length));
				writer.Write(bytes);
				Store(create.Target);

				break;
			case IrInstruction.ReleaseString release:
				Load(release.Value);
				Write(Opcode.StringRelease);

				break;
			case IrInstruction.CloneString clone:
				Load(clone.Value);
				Write(Opcode.StringClone);
				Store(clone.Target);

				break;
			case IrInstruction.StringByteLength length:
				Load(length.Value);
				Write(Opcode.StringByteLength);
				Store(length.Target);

				break;
			case IrInstruction.StringEqual equal:
				Load(equal.Left);
				Load(equal.Right);
				Write(Opcode.StringEqual);
				writer.Write(equal.Invert);
				Store(equal.Target);

				break;
			case IrInstruction.NewList create:
				WriteListOperation(Opcode.ListNew, create);
				Store(create.Target);

				break;
			case IrInstruction.AppendList append:
				Load(append.List);
				foreach (var value in append.Values)
					Load(value);
				WriteListOperation(Opcode.ListAppend, append);

				break;
			case IrInstruction.ListLength length:
				Load(length.List);
				WriteListOperation(Opcode.ListLength, length);
				Store(length.Target);

				break;
			case IrInstruction.ListGet get:
				Load(get.List);
				Load(get.Index);
				WriteListOperation(Opcode.ListGet, get);
				foreach (var target in get.Targets.Reverse())
					Store(target);

				break;
			case IrInstruction.ReleaseList release:
				Load(release.List);
				WriteListOperation(Opcode.ListRelease, release);

				break;
			case IrInstruction.BindCallback callback:
				Write(Opcode.BindCallback);
				writer.Write(checked((ushort)functions[callback.Function]));
				Store(callback.Target);

				break;
			case IrInstruction.TimerDeadline deadline:
				Load(deadline.Tick);
				Write(Opcode.TimerDeadline);
				Store(deadline.Target);

				break;
			case IrInstruction.ReleaseDescription release:
				Load(release.Description);
				Write(Opcode.ReleaseDescription);

				break;
			case IrInstruction.EmitEvent emission:
				foreach (var word in emission.Payload)
					Load(word);

				Write(emission.ReturnedHandles.Count == 0 ? Opcode.EmitEvent : Opcode.EmitOwnedEvent);
				writer.Write(checked((ushort)emission.Event));
				Store(emission.Status);
				foreach (var handle in emission.ReturnedHandles.Reverse())
					Store(handle);

				break;
			case IrInstruction.ScheduleJob job:
				foreach (var word in job.Request)
					Load(word);

				Load(job.Rank);
				if (job.UtcDeadline is { } utcDeadline)
					Load(utcDeadline);

				foreach (var completion in job.Completions)
					Load(completion.Rank);

				Write((job.JobOnly, job.UtcDeadline is not null) switch
				{
					(true, true) => Opcode.ScheduleOwnedJobAt,
					(false, true) => Opcode.ScheduleJobAt,
					(true, false) => Opcode.ScheduleOwnedJob,
					_ => Opcode.ScheduleJob,
				});
				writer.Write(checked((ushort)functions[job.Function]));
				writer.Write(checked((ushort)job.Completions.Count));

				foreach (var completion in job.Completions)
				{
					writer.Write(checked((ushort)functions[completion.Function]));
					if (job.JobOnly)
						writer.Write((byte)completion.Access);
				}

				Store(job.Status);
				foreach (var handle in job.ReturnedHandles.Reverse())
					Store(handle);

				break;
			case IrInstruction.ConnectEvent connection:
				Load(connection.Description);
				Load(connection.Rank);
				Write(connection.Access == EventPayloadAccess.Read ? Opcode.ConnectEvent : Opcode.ConnectOwnedEvent);
				writer.Write(checked((ushort)components[connection.Component]));
				writer.Write(checked((ushort)connection.Event));
				writer.Write(checked((ushort)functions[connection.Handler]));
				if (connection.Access != EventPayloadAccess.Read)
					writer.Write((byte)connection.Access);

				Store(connection.Description);

				break;
			case IrInstruction.DescribeKeyed keyed:
				foreach (var value in keyed.Values)
					Load(value);
				foreach (var value in keyed.KeyValues)
					Load(value);
				Write(Opcode.DescribeKeyed);
				writer.Write(checked((ushort)components[keyed.Component]));
				writer.Write(checked((ushort)keys[keyed.KeyType]));
				Store(keyed.Target);

				break;
			case IrInstruction.DescribeConfigured configured:
				foreach (var value in configured.Values)
					Load(value);
				Write(Opcode.DescribeConfigured);
				writer.Write(checked((ushort)components[configured.Component]));
				Store(configured.Target);

				break;
			case IrInstruction.ReadDescriptionConfiguration read:
				Load(read.Description);
				Write(Opcode.ReadDescriptionConfiguration);
				writer.Write(checked((ushort)components[read.Component]));
				writer.Write(checked((ushort)read.Field.Index));
				Store(read.Target);

				break;
			case IrInstruction.LoadConfiguration configuration:
				Write(Opcode.LoadConfiguration);
				writer.Write(checked((ushort)configuration.Field.Index));
				Store(configuration.Target);

				break;
			case IrInstruction.DescribeComponent description:
				Write(Opcode.DescribeComponent);
				writer.Write(checked((ushort)components[description.Component]));
				Store(description.Target);

				break;
			case IrInstruction.Constant constant:
				Push(constant.Target.Type, constant.Bits);
				Store(constant.Target);

				break;
			case IrInstruction.LoadGlobal global:
				var constantGlobal = globals[global.Name];
				Push(constantGlobal.Type, constantGlobal.Bits);
				Store(global.Target);

				break;
			case IrInstruction.LoadField field:
				Write(Opcode.LoadField);
				writer.Write(checked((ushort)field.Field.Index));
				Store(field.Target);

				break;
			case IrInstruction.StoreField field:
				Load(field.Source);
				Write(Opcode.StoreField);
				writer.Write(checked((ushort)field.Field.Index));

				break;
			case IrInstruction.Copy copy:
				Load(copy.Source);
				Store(copy.Target);

				break;
			case IrInstruction.CopyPacked copy:
				Write(Opcode.CopyPacked);
				writer.Write(checked((ushort)copy.Target.Index));
				writer.Write(checked((ushort)copy.TargetOffset));
				writer.Write(checked((ushort)copy.Source.Index));
				writer.Write(checked((ushort)copy.SourceOffset));
				writer.Write(checked((ushort)copy.ByteCount));

				break;
			case IrInstruction.IndexedCopy indexed:
				Write(Opcode.IndexedCopy);
				writer.Write(checked((ushort)indexed.Array.Index));
				writer.Write(checked((ushort)indexed.Element.Index));
				writer.Write(checked((ushort)indexed.Index.Index));
				writer.Write(checked((ushort)indexed.Length));
				writer.Write(checked((ushort)indexed.ElementSlots));
				writer.Write((byte)indexed.Access);

				break;
			case IrInstruction.Convert convert:
				Load(convert.Source);
				Write(Opcode.Convert);
				writer.Write((byte)convert.Source.Type);
				writer.Write((byte)convert.Target.Type);
				Store(convert.Target);

				break;
			case IrInstruction.Binary binary:
				Load(binary.Left);
				Load(binary.Right);
				Write(Opcode.Binary);
				writer.Write((byte)binary.Operator);
				writer.Write((byte)binary.Left.Type);
				Store(binary.Target);

				break;
			case IrInstruction.Call call:
				foreach (var argument in call.Arguments)
					Load(argument);

				Write(Opcode.Call);
				writer.Write(checked((ushort)functions[call.Function]));
				for (var index = call.Targets.Count - 1; index >= 0; index--)
					Store(call.Targets[index]);

				break;
			default:
				throw new InvalidOperationException("Unsupported IR instruction.");
		}
	}

	private void EmitTerminator(IrTerminator terminator)
	{
		switch (terminator)
		{
			case IrTerminator.Jump jump:
				Jump(Opcode.Jump, jump.Target);

				break;
			case IrTerminator.Branch branch:
				Load(branch.Condition);
				Jump(Opcode.BranchFalse, branch.FalseTarget);
				Jump(Opcode.Jump, branch.TrueTarget);

				break;
			case IrTerminator.Return ret:
				if (ret.Values.Count == 0)
				{
					Write(Opcode.ReturnVoid);

					return;
				}

				foreach (var value in ret.Values)
					Load(value);

				Write(Opcode.Return);

				break;
			default:
				throw new InvalidOperationException("Unsupported IR terminator.");
		}
	}

	private void Push(PrimitiveType type, ulong bits)
	{
		Write(Opcode.PushConstant);
		writer.Write((byte)type);
		writer.Write(bits);
	}

	private void Load(IrSlot slot)
	{
		Write(Opcode.LoadLocal);
		writer.Write(checked((ushort)slot.Index));
	}

	private void Store(IrSlot slot)
	{
		Write(Opcode.StoreLocal);
		writer.Write(checked((ushort)slot.Index));
	}

	private void Jump(Opcode opcode, int block)
	{
		Write(opcode);
		jumps.Add((writer.BaseStream.Position, block));
		writer.Write(0u);
	}

	private void Write(Opcode opcode) => writer.Write((byte)opcode);
}
