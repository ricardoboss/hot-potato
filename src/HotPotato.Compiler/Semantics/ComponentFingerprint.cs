using System.Security.Cryptography;
using System.Text;
using HotPotato.Compiler.Ir;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal static class ComponentFingerprint
{
	public static byte[] ComputeLayout(ComponentSymbol component)
	{
		using var bytes = new MemoryStream();
		using var writer = new BinaryWriter(bytes, Encoding.UTF8, leaveOpen: true);
		writer.Write(component.Name);
		writer.Write(component.StateTypeName);
		writer.Write(component.Fields.Count);

		foreach (var field in component.Fields.Values)
		{
			writer.Write(field.Field.Name);
			writer.Write((byte)field.Field.Type);
		}

		writer.Write(component.Configuration.Count);

		foreach (var property in component.Configuration.Values)
		{
			writer.Write(property.Name);
			writer.Write(ValueTypeSymbol.StructuralIdentity(property.Type));
			writer.Write(property.Type.Layout.Count);
			foreach (var word in property.Type.Layout)
				writer.Write((byte)word);
		}

		writer.Write(component.Events.Count);

		foreach (var member in component.Events.Values)
		{
			writer.Write(member.Name);
			writer.Write(ValueTypeSymbol.StructuralIdentity(member.Payload));
			writer.Write(member.Payload.Layout.Count);
			foreach (var word in member.Payload.Layout)
				writer.Write((byte)word);

			writer.Write(member.Coalescing);
		}

		writer.Flush();

		return SHA256.HashData(bytes.GetBuffer().AsSpan(0, checked((int)bytes.Length)));
	}

	public static byte[] Compute(ComponentSymbol component,
		IReadOnlyList<IrField> fields,
		IReadOnlyList<string> methods,
		IReadOnlyList<IrFunction> functions,
		IReadOnlyDictionary<string, IrGlobal> globals,
		Declarations declarations)
	{
		var byName = functions.ToDictionary(function => function.Name, StringComparer.Ordinal);
		var reachable = new HashSet<string>(StringComparer.Ordinal);
		var pending = new Stack<string>(methods);

		while (pending.TryPop(out var name))
		{
			if (!reachable.Add(name))
				continue;

			foreach (var instruction in byName[name].Blocks.SelectMany(block => block.Instructions))
			{
				if (instruction is IrInstruction.Call call)
					pending.Push(call.Function);
				else if (instruction is IrInstruction.ScheduleJob job)
					pending.Push(job.Function);
			}
		}

		using var bytes = new MemoryStream();
		using var writer = new BinaryWriter(bytes, Encoding.UTF8, leaveOpen: true);
		writer.Write(component.Name);
		WriteAttributes(writer, component.Declaration);
		writer.Write(fields.Count);

		foreach (var field in fields)
		{
			writer.Write(field.Name);
			writer.Write((byte)field.Type);
			writer.Write(field.InitialBits);
		}

		writer.Write(component.Configuration.Count);

		foreach (var property in component.Configuration.Values)
		{
			writer.Write(property.Name);
			writer.Write(property.Type.Name);
			writer.Write(property.Type.Layout.Count);
			foreach (var word in property.Type.Layout)
				writer.Write((byte)word);
			writer.Write(property.Initializer is not null);
			if (property.Initializer is not null)
				for (var word = 0; word < property.Type.Layout.Count; word++)
					writer.Write(globals[component.ConfigurationDefault(property, word)].Bits);
		}

		if (component.Events.Count != 0)
		{
			writer.Write("events");
			writer.Write(component.Events.Count);

			foreach (var member in component.Events.Values)
			{
				writer.Write(member.Name);
				writer.Write(ValueTypeSymbol.StructuralIdentity(member.Payload));
				writer.Write(member.Payload.Layout.Count);
				foreach (var word in member.Payload.Layout)
					writer.Write((byte)word);

				writer.Write(member.Coalescing);
			}
		}

		writer.Write(reachable.Count);

		foreach (var name in reachable.Order(StringComparer.Ordinal))
		{
			var function = byName[name];
			writer.Write(function.Name);
			WriteAttributes(writer, declarations.Functions[name].Declaration);
			writer.Write(function.Initializer is not null);
			writer.Write(function.ChildDescriptions);

			if (function.Initializer is { } initializer)
			{
				writer.Write(initializer.ErrorType);
				writer.Write((byte)initializer.Tag);
				writer.Write(initializer.Cases.Count);
				foreach (var @case in initializer.Cases)
					writer.Write(@case);
			}

			writer.Write(function.ReturnLayout.Count);
			foreach (var word in function.ReturnLayout)
				writer.Write((byte)word);
			writer.Write(function.Parameters.Count);
			foreach (var parameter in function.Parameters)
				writer.Write((byte)parameter.Type);
			writer.Write(function.Slots.Count);
			foreach (var slot in function.Slots)
				writer.Write((byte)slot.Type);
			writer.Write(function.ExternalEffects.HasValue);

			if (function.ExternalEffects is { } effects)
			{
				writer.Write((byte)effects);
				writer.Write(function.ExternalContext);
				if (function.ExternalValueAccess is { } access)
				{
					writer.Write(access.Length);
					writer.Write(access);
				}
			}

			writer.Write(function.Blocks.Count);

			foreach (var block in function.Blocks)
			{
				writer.Write(block.Id);
				writer.Write(block.Instructions.Count);
				foreach (var instruction in block.Instructions)
					WriteInstruction(writer, instruction, globals);
				WriteTerminator(writer, block.Terminator);
			}
		}

		writer.Flush();

		return SHA256.HashData(bytes.GetBuffer().AsSpan(0, checked((int)bytes.Length)));
	}

	private static void WriteAttributes(BinaryWriter writer, AstNode declaration)
	{
		var attributes = declaration.Children.Where(child => child.Kind == AstKind.Attributes)
			.SelectMany(child => child.Children)
			.Select(child => child.Value!)
			.Order(StringComparer.Ordinal)
			.ToList();
		writer.Write(attributes.Count);
		foreach (var attribute in attributes)
			writer.Write(attribute);
	}

	private static void WriteInstruction(BinaryWriter writer,
		IrInstruction instruction,
		IReadOnlyDictionary<string, IrGlobal> globals)
	{
		switch (instruction)
		{
			case IrInstruction.NewString create:
				writer.Write((byte)20);
				writer.Write(create.Target.Index);
				writer.Write(create.Text);

				break;
			case IrInstruction.ReleaseString release:
				writer.Write((byte)21);
				writer.Write(release.Value.Index);

				break;
			case IrInstruction.CloneString clone:
				writer.Write((byte)22);
				writer.Write(clone.Target.Index);
				writer.Write(clone.Value.Index);

				break;
			case IrInstruction.StringByteLength length:
				writer.Write((byte)23);
				writer.Write(length.Target.Index);
				writer.Write(length.Value.Index);

				break;
			case IrInstruction.StringEqual equal:
				writer.Write((byte)24);
				writer.Write(equal.Target.Index);
				writer.Write(equal.Left.Index);
				writer.Write(equal.Right.Index);
				writer.Write(equal.Invert);

				break;
			case IrInstruction.ListOperation operation:
				writer.Write((byte)13);
				writer.Write(operation.ElementLayout.Count);
				foreach (var word in operation.ElementLayout)
					writer.Write((byte)word);

				switch (operation)
				{
					case IrInstruction.NewList create:
						writer.Write((byte)1);
						writer.Write(create.Target.Index);

						break;
					case IrInstruction.AppendList append:
						writer.Write((byte)2);
						writer.Write(append.List.Index);
						foreach (var value in append.Values)
							writer.Write(value.Index);

						break;
					case IrInstruction.ListLength length:
						writer.Write((byte)3);
						writer.Write(length.Target.Index);
						writer.Write(length.List.Index);

						break;
					case IrInstruction.ListGet get:
						writer.Write((byte)4);
						writer.Write(get.List.Index);
						writer.Write(get.Index.Index);
						foreach (var target in get.Targets)
							writer.Write(target.Index);

						break;
					case IrInstruction.ReleaseList release:
						writer.Write((byte)5);
						writer.Write(release.List.Index);

						break;
				}

				break;
			case IrInstruction.BindCallback callback:
				writer.Write((byte)12);
				writer.Write(callback.Target.Index);
				writer.Write(callback.Function);

				break;
			case IrInstruction.TimerDeadline deadline:
				writer.Write((byte)10);
				writer.Write(deadline.Target.Index);
				writer.Write(deadline.Tick.Index);

				break;
			case IrInstruction.ReleaseDescription release:
				writer.Write((byte)18);
				writer.Write(release.Description.Index);

				break;
			case IrInstruction.EmitEvent emission:
				writer.Write((byte)(emission.ReturnedHandles.Count == 0 ? 21 : 22));
				writer.Write(emission.Status.Index);
				writer.Write(emission.Event);
				writer.Write(emission.Payload.Count);
				foreach (var word in emission.Payload)
					writer.Write(word.Index);

				if (emission.ReturnedHandles.Count != 0)
				{
					writer.Write(emission.ReturnedHandles.Count);
					foreach (var handle in emission.ReturnedHandles)
						writer.Write(handle.Index);
				}

				break;
			case IrInstruction.ScheduleJob job:
				writer.Write((byte)((job.JobOnly, job.UtcDeadline is not null) switch
				{
					(true, true) => 31,
					(false, true) => 30,
					(true, false) => 25,
					_ => 24,
				}));
				writer.Write(job.Status.Index);
				writer.Write(job.Function);
				writer.Write(job.Completions.Count);

				foreach (var completion in job.Completions)
				{
					writer.Write(completion.Function);
					writer.Write(completion.Rank.Index);
					if (job.JobOnly)
						writer.Write((byte)completion.Access);
				}

				writer.Write(job.Rank.Index);
				if (job.UtcDeadline is { } utcDeadline)
					writer.Write(utcDeadline.Index);

				writer.Write(job.Request.Count);
				foreach (var word in job.Request)
					writer.Write(word.Index);

				if (job.JobOnly)
				{
					writer.Write(job.ReturnedHandles.Count);
					foreach (var handle in job.ReturnedHandles)
						writer.Write(handle.Index);
				}

				break;
			case IrInstruction.ConnectEvent connection:
				writer.Write((byte)(connection.Access == EventPayloadAccess.Read ? 20 : 23));
				writer.Write(connection.Description.Index);
				writer.Write(connection.Component);
				writer.Write(connection.Event);
				writer.Write(connection.Handler);
				writer.Write(connection.Rank.Index);
				if (connection.Access != EventPayloadAccess.Read)
					writer.Write((byte)connection.Access);

				break;
			case IrInstruction.DescribeKeyed keyed:
				writer.Write((byte)19);
				writer.Write(keyed.Target.Index);
				writer.Write(keyed.Component);
				writer.Write(keyed.Values.Count);
				foreach (var value in keyed.Values)
					writer.Write(value.Index);
				writer.Write(keyed.KeyType);
				writer.Write(keyed.KeyValues.Count);
				foreach (var value in keyed.KeyValues)
					writer.Write(value.Index);

				break;
			case IrInstruction.DescribeConfigured configured:
				writer.Write((byte)16);
				writer.Write(configured.Target.Index);
				writer.Write(configured.Component);
				writer.Write(configured.Values.Count);
				foreach (var value in configured.Values)
					writer.Write(value.Index);

				break;
			case IrInstruction.ReadDescriptionConfiguration read:
				writer.Write((byte)30);
				writer.Write(read.Target.Index);
				writer.Write(read.Description.Index);
				writer.Write(read.Component);
				writer.Write(read.Field.Index);

				break;
			case IrInstruction.LoadConfiguration configuration:
				writer.Write((byte)17);
				writer.Write(configuration.Target.Index);
				writer.Write(configuration.Field.Index);

				break;
			case IrInstruction.DescribeComponent description:
				writer.Write((byte)9);
				writer.Write(description.Target.Index);
				writer.Write(description.Component);

				break;
			case IrInstruction.Constant constant:
				writer.Write((byte)1);
				writer.Write(constant.Target.Index);
				writer.Write(constant.Bits);

				break;
			case IrInstruction.LoadGlobal global:
				writer.Write((byte)2);
				writer.Write(global.Target.Index);
				writer.Write(global.Name);
				writer.Write((byte)globals[global.Name].Type);
				writer.Write(globals[global.Name].Bits);

				break;
			case IrInstruction.Copy copy:
				writer.Write((byte)3);
				writer.Write(copy.Target.Index);
				writer.Write(copy.Source.Index);

				break;
			case IrInstruction.CopyPacked copy:
				writer.Write((byte)11);
				writer.Write(copy.Target.Index);
				writer.Write(copy.TargetOffset);
				writer.Write(copy.Source.Index);
				writer.Write(copy.SourceOffset);
				writer.Write(copy.ByteCount);

				break;
			case IrInstruction.IndexedCopy indexed:
				writer.Write((byte)31);
				writer.Write(indexed.Array.Index);
				writer.Write(indexed.Element.Index);
				writer.Write(indexed.Index.Index);
				writer.Write(indexed.Length);
				writer.Write(indexed.ElementSlots);
				writer.Write((byte)indexed.Access);

				break;
			case IrInstruction.Convert convert:
				writer.Write((byte)4);
				writer.Write(convert.Target.Index);
				writer.Write(convert.Source.Index);

				break;
			case IrInstruction.Binary binary:
				writer.Write((byte)5);
				writer.Write(binary.Target.Index);
				writer.Write((byte)binary.Operator);
				writer.Write(binary.Left.Index);
				writer.Write(binary.Right.Index);

				break;
			case IrInstruction.Call call:
				writer.Write((byte)6);
				writer.Write(call.Targets.Count);
				foreach (var target in call.Targets)
					writer.Write(target.Index);
				writer.Write(call.Function);
				writer.Write(call.Arguments.Count);
				foreach (var argument in call.Arguments)
					writer.Write(argument.Index);

				break;
			case IrInstruction.LoadField field:
				writer.Write((byte)7);
				writer.Write(field.Target.Index);
				writer.Write(field.Field.Index);

				break;
			case IrInstruction.StoreField field:
				writer.Write((byte)8);
				writer.Write(field.Field.Index);
				writer.Write(field.Source.Index);

				break;
			default:
				throw new InvalidOperationException("Unknown IR instruction.");
		}
	}

	private static void WriteTerminator(BinaryWriter writer, IrTerminator terminator)
	{
		switch (terminator)
		{
			case IrTerminator.Jump jump:
				writer.Write((byte)1);
				writer.Write(jump.Target);

				break;
			case IrTerminator.Branch branch:
				writer.Write((byte)2);
				writer.Write(branch.Condition.Index);
				writer.Write(branch.TrueTarget);
				writer.Write(branch.FalseTarget);

				break;
			case IrTerminator.Return result:
				writer.Write((byte)3);
				writer.Write(result.Values.Count);
				foreach (var value in result.Values)
					writer.Write(value.Index);

				break;
			default:
				throw new InvalidOperationException("Unknown IR terminator.");
		}
	}
}
