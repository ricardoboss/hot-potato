using System.Globalization;
using System.Text;
using HotPotato.Compiler.Ir;
using HotPotato.Compiler.Types;

namespace HotPotato.Tooling;

public static class IrTextWriter
{
	public static string Write(IrProgram program)
	{
		var text = new StringBuilder();

		foreach (var global in program.Globals)
			_ = text.AppendLine($"const {global.Name}: {global.Type.DisplayName()} = {Bits(global.Type, global.Bits)}");

		foreach (var component in program.Components)
		{
			if (text.Length != 0)
				_ = text.AppendLine();
			_ = text.AppendLine($"component {component.Name}");
			foreach (var field in component.Fields)
				_ = text.AppendLine(
					$"  field {field.Name}: {field.Type.DisplayName()} = {Bits(field.Type, field.InitialBits)}");
		}

		foreach (var function in program.Functions)
		{
			if (text.Length != 0)
				_ = text.AppendLine();

			var parameters = string.Join(", ", function.Parameters.Select(Declaration));
			_ = text.AppendLine(
				$"{(function.ExternalEffects is null ? "function" : "external function")} " +
				$"{function.Name}({parameters}) -> {Layout(function.ReturnLayout)}");

			foreach (var block in function.Blocks)
			{
				_ = text.AppendLine($"  bb{block.Id}:");

				foreach (var instruction in block.Instructions)
					_ = text.AppendLine($"    {Describe(instruction)}");

				_ = text.AppendLine($"    {Describe(block.Terminator)}");
			}
		}

		return text.ToString();
	}

	private static string Layout(IReadOnlyList<PrimitiveType> words) => words switch
	{
		[] => "void",
		[var scalar] => scalar.DisplayName(),
		_ => $"({string.Join(", ", words.Select(word => word.DisplayName()))})",
	};

	private static string Declaration(IrSlot slot) => $"{Slot(slot)}: {slot.Type.DisplayName()}";

	private static string Slot(IrSlot slot) => slot.Name is { } name ? $"%{slot.Index}({name})" : $"%{slot.Index}";

	private static string Bits(PrimitiveType type, ulong bits) => type switch
	{
		PrimitiveType.Bool => bits == 0 ? "false" : "true",
		_ when type.IsSigned() => unchecked((long)bits).ToString(CultureInfo.InvariantCulture),
		_ => bits.ToString(CultureInfo.InvariantCulture),
	};

	private static string Describe(IrInstruction instruction) => instruction switch
	{
		IrInstruction.NewString create =>
			$"{Declaration(create.Target)} = new-string \"{System.Text.Json.JsonEncodedText.Encode(create.Text)}\"",
		IrInstruction.ReleaseString release => $"string-release {Slot(release.Value)}",
		IrInstruction.CloneString clone => $"{Declaration(clone.Target)} = string-clone {Slot(clone.Value)}",
		IrInstruction.StringByteLength length =>
			$"{Declaration(length.Target)} = string-byte-length {Slot(length.Value)}",
		IrInstruction.StringEqual equal =>
			$"{Declaration(equal.Target)} = string-compare {Slot(equal.Left)} {Slot(equal.Right)} ({equal.Invert})",
		IrInstruction.NewList create => $"{Declaration(create.Target)} = new-list {Layout(create.ElementLayout)}",
		IrInstruction.AppendList append =>
			$"list-append {Slot(append.List)}, {string.Join(", ", append.Values.Select(Slot))}",
		IrInstruction.ListLength length => $"{Declaration(length.Target)} = list-length {Slot(length.List)}",
		IrInstruction.ListGet get =>
			$"{string.Join(", ", get.Targets.Select(Declaration))} = list-get {Slot(get.List)}, {Slot(get.Index)}",
		IrInstruction.ReleaseList release => $"list-release {Slot(release.List)}",
		IrInstruction.BindCallback callback => $"{Declaration(callback.Target)} = bind-callback {callback.Function}",
		IrInstruction.TimerDeadline deadline =>
			$"{Declaration(deadline.Target)} = timer-deadline {Slot(deadline.Tick)}",
		IrInstruction.ReleaseDescription release => $"release-description {Slot(release.Description)}",
		IrInstruction.EmitEvent emission =>
			$"{Slot(emission.Status)} = emit event {emission.Event} ({string.Join(", ", emission.Payload.Select(Slot))})",
		IrInstruction.ScheduleJob job =>
			$"{Declaration(job.Status)} = schedule-job {job.Function}, " +
			$"completions {string.Join(", ", job.Completions.Select(completion => completion.Function))}, " +
			$"rank {job.Rank.Index}" + (job.UtcDeadline is { } deadline ? $", at {Slot(deadline)}" : ""),
		IrInstruction.ConnectEvent { IsInitializationFailure: true } failure =>
			$"{Slot(failure.Description)} = connect initialization failure to {failure.Handler}",
		IrInstruction.ConnectEvent connection =>
			$"{Slot(connection.Description)} = connect {connection.Component}.{connection.Event} " +
			$"to {connection.Handler} rank {Slot(connection.Rank)}",
		IrInstruction.DescribeKeyed keyed => $"{Slot(keyed.Target)} = describe {keyed.Component} " +
		                                     $"key {keyed.KeyType} {string.Join(", ", keyed.KeyValues.Select(Slot))}",
		IrInstruction.DescribeConfigured configured => $"{Slot(configured.Target)} = describe {configured.Component} " +
		                                               string.Join(", ", configured.Values.Select(Slot)),
		IrInstruction.LoadConfiguration configuration =>
			$"{Declaration(configuration.Target)} = load-configuration {configuration.Field.Name}",
		IrInstruction.DescribeComponent description => $"{Slot(description.Target)} = describe {description.Component}",
		IrInstruction.Constant constant =>
			$"{Declaration(constant.Target)} = const {Bits(constant.Target.Type, constant.Bits)}",
		IrInstruction.LoadGlobal global => $"{Declaration(global.Target)} = load-global {global.Name}",
		IrInstruction.LoadField field => $"{Declaration(field.Target)} = load-field {field.Field.Name}",
		IrInstruction.StoreField field => $"store-field {field.Field.Name}, {Slot(field.Source)}",
		IrInstruction.Copy copy => $"{Declaration(copy.Target)} = copy {Slot(copy.Source)}",
		IrInstruction.CopyPacked copy =>
			$"copy-packed {Slot(copy.Target)}+{copy.TargetOffset}, {Slot(copy.Source)}+{copy.SourceOffset}, " +
			$"{copy.ByteCount} bytes",
		IrInstruction.Convert convert => $"{Declaration(convert.Target)} = convert {Slot(convert.Source)}",
		IrInstruction.Binary binary =>
			$"{Declaration(binary.Target)} = {binary.Operator.ToString().ToLowerInvariant()} " +
			$"{Slot(binary.Left)}, {Slot(binary.Right)}",
		IrInstruction.Call call => DescribeCall(call),
		_ => throw new InvalidOperationException("Unknown IR instruction."),
	};

	private static string DescribeCall(IrInstruction.Call call)
	{
		var targets = call.Targets.Count == 0 ? "" : string.Join(", ", call.Targets.Select(Declaration)) + " = ";

		return $"{targets}call {call.Function}({string.Join(", ", call.Arguments.Select(Slot))})";
	}

	private static string Describe(IrTerminator terminator) => terminator switch
	{
		IrTerminator.Jump jump => $"jump bb{jump.Target}",
		IrTerminator.Branch branch =>
			$"branch {Slot(branch.Condition)} -> bb{branch.TrueTarget}, bb{branch.FalseTarget}",
		IrTerminator.Return ret => ret.Values.Count == 0
			? "return"
			: $"return {string.Join(", ", ret.Values.Select(Slot))}",
		_ => throw new InvalidOperationException("Unknown IR terminator."),
	};
}
