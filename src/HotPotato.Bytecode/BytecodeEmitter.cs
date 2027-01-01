using System.Buffers.Binary;
using System.Text;
using HotPotato.Compiler.Ir;
using HotPotato.Compiler.Types;

namespace HotPotato.Bytecode;

public static class BytecodeEmitter
{
	public const string MissingEntryPoint =
		"An application requires a nonblocking entry point returning ComponentDescription.";

	public static BytecodeImage EmitApplication(IrProgram program, bool debug = true)
	{
		if (!program.Functions.Any(function => function.EntryPoint))
			throw new InvalidOperationException(MissingEntryPoint);

		return Emit(program, debug);
	}

	public static BytecodeImage Emit(IrProgram program, bool debug = true)
	{
		if (debug && program.Components.Any(component => component.DebugGetters.Count != 0))
			program = program with
			{
				Functions =
				[
					.. program.Functions,
					.. program.Components.SelectMany(component => component.DebugGetters),
				],
				Components =
				[
					.. program.Components.Select(component => component with
					{
						Methods = [.. component.Methods, .. component.DebugGetters.Select(getter => getter.Name)],
					})
				],
			};

		using var image = new MemoryStream();
		using var output = new BinaryWriter(image, Encoding.UTF8, leaveOpen: true);
		var functions = program.Functions.Select((function, index) => (function.Name, index))
			.ToDictionary(pair => pair.Name, pair => pair.index, StringComparer.Ordinal);
		var components = program.Components.Select((component, index) => (component.Name, index))
			.ToDictionary(pair => pair.Name, pair => pair.index, StringComparer.Ordinal);
		var globals = program.Globals.ToDictionary(global => global.Name, StringComparer.Ordinal);
		List<BytecodeSourceLocation> sourceMap = [];
		List<IReadOnlyList<PrimitiveType>> layouts = [];
		foreach (var operation in program.Functions.SelectMany(function => function.Blocks)
			         .SelectMany(block => block.Instructions)
			         .OfType<IrInstruction.ListOperation>())
			if (!layouts.Any(layout => layout.SequenceEqual(operation.ElementLayout)))
				layouts.Add(operation.ElementLayout);

		var keyLayouts = program.Functions.SelectMany(function => function.Blocks)
			.SelectMany(block => block.Instructions)
			.OfType<IrInstruction.DescribeKeyed>()
			.GroupBy(key => key.KeyType, StringComparer.Ordinal)
			.Select(group => group.First())
			.ToList();
		var keys = keyLayouts.Select((key, index) => (key.KeyType, index))
			.ToDictionary(pair => pair.KeyType, pair => pair.index, StringComparer.Ordinal);

		output.Write(BytecodeFormat.Magic);
		output.Write(BytecodeFormat.Version);
		output.Write(checked((ushort)program.Functions.Count));

		for (var index = 0; index < program.Functions.Count; index++)
		{
			var function = program.Functions[index];
			var name = Encoding.UTF8.GetBytes(function.Name);
			output.Write(checked((ushort)name.Length));
			output.Write(name);
			WriteLayout(output, function.ReturnLayout);
			output.Write(checked((ushort)function.Parameters.Count));
			output.Write(checked((ushort)function.Slots.Count));

			foreach (var slot in function.Slots)
				output.Write((byte)slot.Type);

			if (function.ExternalEffects is { } effects)
			{
				if (function.ExternalValueAccess is { } access)
				{
					output.Write(checked((uint)(3 + access.Length)));
					output.Write((byte)0);
					output.Write((byte)effects);
					output.Write((byte)2);
					output.Write(access);
				}
				else
				{
					output.Write(function.ExternalContext ? 3u : 2u);
					output.Write((byte)0);
					output.Write((byte)effects);
					if (function.ExternalContext)
						output.Write((byte)1);
				}

				continue;
			}

			using var code = new MemoryStream();
			using var writer = new BinaryWriter(code, Encoding.UTF8, leaveOpen: true);
			new FunctionEmitter(writer, functions, globals, components, layouts, keys, index, sourceMap, debug)
				.Emit(function);
			output.Write(checked((uint)code.Length));
			output.Write(code.GetBuffer().AsSpan(0, checked((int)code.Length)));
		}

		Span<byte> initialBits = stackalloc byte[8];
		output.Write(checked((ushort)program.Components.Count));

		foreach (var component in program.Components)
		{
			var name = Encoding.UTF8.GetBytes(component.Name);
			output.Write(checked((ushort)name.Length));
			output.Write(name);

			if (component.CodeIdentity.Length != 32)
				throw new InvalidOperationException("Invalid component code identity.");
			output.Write(component.CodeIdentity);
			output.Write(checked((ushort)component.Fields.Count));
			foreach (var field in component.Fields)
				output.Write((byte)field.Type);

			foreach (var field in component.Fields)
			{
				BinaryPrimitives.WriteUInt64LittleEndian(initialBits, field.InitialBits);
				var width = field.Type.StorageWidth();
				output.Write(initialBits[..width]);
			}

			output.Write(checked((ushort)component.Methods.Count));
			foreach (var method in component.Methods)
				output.Write(checked((ushort)functions[method]));
		}

		var jobs = program.Functions.SelectMany(function => function.Blocks)
			.SelectMany(block => block.Instructions)
			.OfType<IrInstruction.ScheduleJob>()
			.ToList();
		if (jobs.Count != 0)
			output.Write(jobs.Any(job => job.JobOnly) ? "JOB2"u8 : "JOBS"u8);
		if (jobs.Any(job => job.UtcDeadline is not null))
			output.Write("JUTC"u8);

		if (layouts.Count != 0)
		{
			output.Write("LIST"u8);
			output.Write(checked((ushort)layouts.Count));

			foreach (var layout in layouts)
			{
				output.Write(checked((ushort)layout.Count));
				foreach (var word in layout)
					output.Write((byte)word);
			}
		}

		if (program.Components.Any(component => component.Configuration.Count != 0) ||
		    program.Functions.SelectMany(function => function.Blocks)
			    .SelectMany(block => block.Instructions)
			    .Any(instruction => instruction is IrInstruction.ReleaseDescription))
		{
			output.Write("CONF"u8);

			foreach (var component in program.Components)
			{
				output.Write(checked((ushort)component.Configuration.Count));
				foreach (var field in component.Configuration)
					output.Write((byte)field.Type);
			}
		}

		if (keyLayouts.Count != 0)
		{
			output.Write("KEYS"u8);
			output.Write(checked((ushort)keyLayouts.Count));

			foreach (var key in keyLayouts)
			{
				var name = Encoding.UTF8.GetBytes(key.KeyType);
				output.Write(checked((ushort)name.Length));
				output.Write(name);
				output.Write(checked((ushort)key.KeyValues.Count));
				foreach (var slot in key.KeyValues)
					output.Write((byte)slot.Type);
			}
		}

		if (program.Components.Any(component => component.Events.Count != 0))
		{
			var chained = program.Functions.Any(function => function.Blocks.SelectMany(block => block.Instructions)
				.OfType<IrInstruction.ConnectEvent>()
				.Where(connection => !connection.IsInitializationFailure)
				.GroupBy(connection => (connection.Description, connection.Event))
				.Any(group => group.Skip(1).Any()));
			var owned = program.Components.SelectMany(component => component.Events)
				.Any(member => member.Payload.Any(word => word.IsOwnedHandleSlot()));
			output.Write(owned ? "EVN3"u8 : chained ? "EVN2"u8 : "EVNT"u8);

			foreach (var component in program.Components)
			{
				output.Write(checked((ushort)component.Events.Count));

				foreach (var member in component.Events)
				{
					output.Write(member.Coalescing ? (byte)1 : (byte)0);
					output.Write(checked((ushort)member.Payload.Count));
					foreach (var word in member.Payload)
						output.Write((byte)word);
				}
			}
		}

		if (program.ResourceLimits.Count != 0)
		{
			output.Write("LIMT"u8);
			output.Write(checked((byte)program.ResourceLimits.Count));

			foreach (var (limit, value) in program.ResourceLimits.OrderBy(pair => pair.Key))
			{
				output.Write((byte)limit);
				output.Write(value);
			}
		}

		if (program.Functions.SelectMany(function => function.Blocks)
		    .SelectMany(block => block.Instructions)
		    .OfType<IrInstruction.ConnectEvent>()
		    .Any(connection => connection.IsInitializationFailure))
			output.Write("FAIL"u8);

		if (program.Components.Any(component => component.LayoutIdentity is not null && component.Configuration.Count != 0) ||
		    program.Functions.Any(function => function.ConfigurationChanged))
			output.Write("CDUP"u8);

		if (program.Functions.SelectMany(function => function.Blocks)
		    .SelectMany(block => block.Instructions)
		    .OfType<IrInstruction.Binary>()
		    .Any(operation => operation.Operator is >= BinaryOperator.BitAnd and <= BinaryOperator.ShiftRight))
			output.Write("BITS"u8);

		if (program.Functions.SelectMany(function => function.Blocks)
		    .SelectMany(block => block.Instructions)
		    .Any(instruction => instruction is IrInstruction.IndexedCopy) ||
		    debug && program.Functions.Any(function => function.DebugResultUsesInlineArray))
			output.Write("INDX"u8);

		if (debug)
		{
			var results = program.Functions.Select((function, index) => (function.DebugResultType, index))
				.Where(pair => pair.DebugResultType is not null)
				.ToList();
			if (results.Count != 0)
			{
				output.Write("DBGR"u8);
				output.Write(checked((ushort)results.Count));

				foreach (var (type, index) in results)
				{
					output.Write(checked((ushort)index));
					output.Write(checked((uint)type!.Length));
					output.Write(type);
				}
			}
		}

		if (debug && program.Components.Count != 0 &&
		    program.Components.All(component => component.LayoutIdentity is not null))
		{
			output.Write("LAYO"u8);
			foreach (var component in program.Components)
			{
				if (component.LayoutIdentity is not { Length: 32, } identity)
					throw new InvalidOperationException("Invalid component layout identity.");

				output.Write(identity);
			}
		}

		return new(image.ToArray(), sourceMap);
	}

	private static void WriteLayout(BinaryWriter output, IReadOnlyList<PrimitiveType> words)
	{
		if (words.Contains(PrimitiveType.Void))
			throw new InvalidOperationException("Void cannot occupy a value slot.");

		switch (words)
		{
			case []:
				output.Write((byte)PrimitiveType.Void);

				return;
			case [var scalar]:
				output.Write((byte)scalar);

				return;
			default:
				output.Write(byte.MaxValue);
				output.Write(checked((ushort)words.Count));
				foreach (var word in words)
					output.Write((byte)word);

				return;
		}
	}
}
