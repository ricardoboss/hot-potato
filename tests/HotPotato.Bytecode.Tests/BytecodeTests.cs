using System.Text;
using HotPotato.Compiler;
using HotPotato.Compiler.Types;
using NUnit.Framework;

namespace HotPotato.Bytecode.Tests;

public sealed class BytecodeTests
{
	[TestCase("", Opcode.PushConstant)]
	[TestCase("[MayBlock]", Opcode.MayBlock)]
	public void EmitsBlockingMarkerOnlyWhenApplicable(string attribute, Opcode expected)
	{
		var result = new CompilerService().Compile($"{attribute} u32 Answer() {{ return 42; }}");
		Assert.That(result.Diagnostics, Is.Empty);
		var image = BytecodeEmitter.Emit(result.Program!, debug: false);
		using var reader = new BinaryReader(new MemoryStream(image.Bytes), Encoding.UTF8);
		reader.ReadBytes(4);
		Assert.That(reader.ReadUInt16(), Is.EqualTo(2));
		Assert.That(reader.ReadUInt16(), Is.EqualTo(1));
		reader.ReadBytes(reader.ReadUInt16());
		reader.ReadByte();
		reader.ReadUInt16();
		reader.ReadBytes(reader.ReadUInt16());
		reader.ReadUInt32();
		Assert.That((Opcode)reader.ReadByte(), Is.EqualTo(expected));
	}

	[Test]
	public void EmitsDeterministicFibonacciWithValidJumpTargets()
	{
		var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "Examples", "basics", "Fibonacci.hp");
		var result = new CompilerService().Compile(File.ReadAllText(path), path);
		Assert.That(result.Diagnostics, Is.Empty);
		var program = result.Program!;
		var image = BytecodeEmitter.Emit(program);
		Assert.That(image.Bytes, Is.EqualTo(BytecodeEmitter.Emit(program).Bytes));
		using var reader = new BinaryReader(new MemoryStream(image.Bytes), Encoding.UTF8);
		Assert.That(reader.ReadBytes(4), Is.EqualTo((byte[])[.. "HPBC"u8]));
		Assert.That(reader.ReadUInt16(), Is.EqualTo(BytecodeFormat.Version));
		Assert.That(reader.ReadUInt16(), Is.EqualTo(1));
		Assert.That(Encoding.UTF8.GetString(reader.ReadBytes(reader.ReadUInt16())), Is.EqualTo("Fibonacci"));
		Assert.That(reader.ReadByte(), Is.EqualTo((byte)PrimitiveType.U64));
		Assert.That(reader.ReadUInt16(), Is.EqualTo(1));
		var slotCount = reader.ReadUInt16();
		Assert.That(slotCount, Is.EqualTo(program.Functions[0].Slots.Count));
		Assert.That(reader.ReadBytes(slotCount)[0], Is.EqualTo((byte)PrimitiveType.U32));
		var code = reader.ReadBytes(checked((int)reader.ReadUInt32()));
		Assert.That(reader.ReadUInt16(), Is.Zero);
		Assert.That(reader.BaseStream.Position, Is.EqualTo(reader.BaseStream.Length));
		using var instructions = new BinaryReader(new MemoryStream(code));
		HashSet<long> boundaries = [];
		List<uint> jumps = [];

		while (instructions.BaseStream.Position < instructions.BaseStream.Length)
		{
			boundaries.Add(instructions.BaseStream.Position);
			var op = (Opcode)instructions.ReadByte();

			switch (op)
			{
				case Opcode.PushConstant:
					_ = instructions.ReadByte();
					_ = instructions.ReadUInt64();

					break;
				case Opcode.LoadLocal:
				case Opcode.StoreLocal:
					Assert.That(instructions.ReadUInt16(), Is.LessThan(slotCount));

					break;
				case Opcode.Convert:
				case Opcode.Binary:
				case Opcode.Call:
					_ = instructions.ReadUInt16();

					break;
				case Opcode.Jump:
				case Opcode.BranchFalse:
					jumps.Add(instructions.ReadUInt32());

					break;
				case Opcode.DebugCallable:
					Assert.That(instructions.BaseStream.Position, Is.EqualTo(1));

					break;
				case Opcode.Return:
				case Opcode.ReturnVoid:
					break;
				default:
					Assert.Fail($"Invalid opcode {op}");

					break;
			}
		}

		Assert.That(jumps, Is.Not.Empty);
		Assert.That(jumps.All(target => boundaries.Contains(target)), Is.True);
		Assert.That(image.SourceMap, Is.Not.Empty);
		Assert.That(
			image.SourceMap.All(location => location.FunctionIndex == 0 && boundaries.Contains(location.Offset)),
			Is.True);
	}
}
