using HotPotato.Compiler.Types;
using NUnit.Framework;

namespace HotPotato.Compiler.Tests;

public sealed class ResultTests
{
	[Test]
	public void ExecutesTaggedResultsAndPropagatesErrors()
	{
		var source = File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory,
			"Examples",
			"errors",
			"CheckedDivision.hp"));
		var result = new CompilerService().Compile(
			source +
			"\nconst u32 Good = OrZero(DivideTwice(100, 2, 5)); const u32 Bad = OrZero(DivideTwice(100, 0, 5));");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		Assert.That(result.Program!.Globals.Single(global => global.Name == "Good").Bits, Is.EqualTo(10UL));
		Assert.That(result.Program.Globals.Single(global => global.Name == "Bad").Bits, Is.Zero);
		PrimitiveType[] layout = [PrimitiveType.U8, PrimitiveType.U32];
		Assert.That(result.Program.Functions.Single(function => function.Name == "Divide").ReturnLayout,
			Is.EqualTo(layout));
	}

	[Test]
	public void PropagatesPayloadFreeSuccessAcrossResultTypes()
	{
		var result = new CompilerService().Compile("""
			enum Failure { Rejected }
			Result<void, Failure> Check(bool ok) {
				if (!ok) { return Error(Failure.Rejected); }
				return Ok();
			}
			Result<u32, Failure> Read(bool ok) {
				try Check(ok);
				return Ok(42);
			}
			u32 Answer(bool ok) {
				return match Read(ok) {
					Ok(value) => value,
					Error(_) => 0,
				};
			}
			const u32 Good = Answer(true);
			const u32 Bad = Answer(false);
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		Assert.That(result.Program!.Globals.Single(global => global.Name == "Good").Bits, Is.EqualTo(42UL));
		Assert.That(result.Program.Globals.Single(global => global.Name == "Bad").Bits, Is.Zero);
	}

	[TestCase("enum E { Bad } Result<i32, E> F() { return Ok(1); } i32 G() { return try F(); }", "HP2002")]
	[TestCase("enum E { Bad } Result<i32, E> F() { return Ok(1); } i32 G() { return match F() { Ok(v) => v }; }",
		"HP2002")]
	[TestCase("enum E { Bad } Result<i32, E> F() { return Error(); }", "HP2005")]
	public void RejectsInvalidResultUse(string source, string code)
	{
		var result = new CompilerService().Compile(source);
		Assert.That(result.Diagnostics.Select(diagnostic => diagnostic.Code), Does.Contain(code));
	}
}
