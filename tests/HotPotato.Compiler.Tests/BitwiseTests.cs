using NUnit.Framework;

namespace HotPotato.Compiler.Tests;

public sealed class BitwiseTests
{
	[Test]
	public void FoldsFixedWidthBitOperationsAndChecksShiftCounts()
	{
		var result = new CompilerService().Compile("""
			const u8 Masked = <u8>0xf0 & <u8>0x3c;
			const u8 Merged = <u8>0x50 | <u8>0x0f;
			const u8 Complement = ~<u8>0x0f;
			const u8 Truncated = <u8>0xff << 1;
			const i8 Signed = <i8>0x40 << 1;
			const u64 Top = <u64>0xffffffffffffffff >> 63;
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		Assert.That(result.Program!.Globals.Select(global => global.Bits),
			Is.EqualTo(new[] { 0x30UL, 0x5fUL, 0xf0UL, 0xfeUL, unchecked((ulong)-128L), 1UL, }));
	}

	[Test]
	public void LeadingZeroCountSpecializesForEveryIntegerWidthWithoutNativeCalls()
	{
		var result = new CompilerService().Compile("""
			import Core.Bits;
			const u32 I8 = LeadingZeroCount(<i8>0);
			const u32 I16 = LeadingZeroCount(-<i16>1);
			const u32 I32 = LeadingZeroCount(<i32>1);
			const u32 I64 = LeadingZeroCount(<i64>1);
			const u32 U8 = LeadingZeroCount(<u8>1);
			const u32 U16 = LeadingZeroCount(<u16>32768);
			const u32 U32 = LeadingZeroCount(<u32>0);
			const u32 U64 = LeadingZeroCount(<u64>1);
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		Assert.That(result.Program!.Globals.Select(global => global.Bits),
			Is.EqualTo(new[] { 8UL, 0UL, 31UL, 63UL, 7UL, 0UL, 32UL, 63UL, }));
		Assert.That(result.Program.Functions.All(function => !function.ExternalEffects.HasValue), Is.True);
	}

	[TestCase("u8 Shift(u8 value) { return value >> 8; }")]
	[TestCase("u64 Shift(u64 value) { return value << 64; }")]
	[TestCase("u8 Shift(u8 value, i32 count) { return value << count; }")]
	public void RejectsInvalidShiftCounts(string source)
	{
		var result = new CompilerService().Compile(source);
		Assert.That(result.Succeeded, Is.False);
	}
}
