using HotPotato.Compiler.Ir;
using HotPotato.Compiler.Types;
using HotPotato.Syntax;
using NUnit.Framework;

namespace HotPotato.Bytecode.Tests;

public sealed class InlineLayoutTests
{
	[Test]
	public void EmitsTypedMultiWordReturnAndStoresCallResultsInReverseStackOrder()
	{
		var span = new SourceText("").Span(0, 0);
		var number = new IrSlot(0, PrimitiveType.U64, null);
		var flag = new IrSlot(1, PrimitiveType.Bool, null);
		IrFunction pair = new("Pair",
			[PrimitiveType.U64, PrimitiveType.Bool],
			[],
			[number, flag],
			[
				new(0,
					[
						new IrInstruction.Constant(number, 42, span),
						new IrInstruction.Constant(flag, 1, span),
					],
					new IrTerminator.Return([number, flag], span)),
			],
			span);
		IrFunction read = new("Read",
			[PrimitiveType.U64],
			[],
			[number, flag],
			[
				new(0,
					[new IrInstruction.Call([number, flag], "Pair", [], span)],
					new IrTerminator.Return([number], span)),
			],
			span);

		var image = BytecodeEmitter.Emit(new([pair, read], []));
		using var reader = new BinaryReader(new MemoryStream(image.Bytes));
		reader.BaseStream.Position = 8;
		_ = reader.ReadBytes(reader.ReadUInt16());
		Assert.That(reader.ReadByte(), Is.EqualTo(byte.MaxValue));
		Assert.That(reader.ReadUInt16(), Is.EqualTo(2));
		Assert.That(reader.ReadBytes(2), Is.EqualTo((byte[])[(byte)PrimitiveType.U64, (byte)PrimitiveType.Bool]));
		Assert.That(reader.ReadUInt16(), Is.Zero);
		_ = reader.ReadBytes(reader.ReadUInt16());
		_ = reader.ReadBytes(checked((int)reader.ReadUInt32()));
		_ = reader.ReadBytes(reader.ReadUInt16());
		_ = reader.ReadByte();
		_ = reader.ReadUInt16();
		_ = reader.ReadBytes(reader.ReadUInt16());
		var code = reader.ReadBytes(checked((int)reader.ReadUInt32()));
		byte[] expected =
		[
			(byte)Opcode.Call, 0, 0,
			(byte)Opcode.StoreLocal, 1, 0,
			(byte)Opcode.StoreLocal, 0, 0,
			(byte)Opcode.LoadLocal, 0, 0,
			(byte)Opcode.Return,
		];
		Assert.That(code, Is.EqualTo(expected));
	}
}
