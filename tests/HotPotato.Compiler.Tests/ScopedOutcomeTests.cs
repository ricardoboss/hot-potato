using NUnit.Framework;

namespace HotPotato.Compiler.Tests;

public sealed class ScopedOutcomeTests
{
	[Test]
	public void HandlesHeterogeneousErrorsAndMultipleCallsOfSameType()
	{
		var result = new CompilerService().Compile("""
			enum FooError { Bad }
			enum BarError { Bad }
			Result<u32, FooError> Foo(bool ok) {
				if (ok) { return Ok(42); }
				return Error(FooError.Bad);
			}
			Result<void, BarError> Bar(bool ok) {
				if (ok) { return Ok(); }
				return Error(BarError.Bad);
			}
			u32 Identity(u32 value) { return value; }
			u32 Answer(bool first, bool second, bool third) {
				return do {
					_ = try Foo(first);
					var value = Identity(try Foo(second));
					try Bar(third);
					yield value;
				} match {
					Ok(value) => value,
					Error(FooError _) => 1,
					Error(BarError _) => 2,
				};
			}
			const u32 Good = Answer(true, true, true);
			const u32 First = Answer(false, true, true);
			const u32 Second = Answer(true, false, true);
			const u32 Third = Answer(true, true, false);
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		Assert.That(result.Program!.Globals.Single(global => global.Name == "Good").Bits, Is.EqualTo(42UL));
		Assert.That(result.Program.Globals.Single(global => global.Name == "First").Bits, Is.EqualTo(1UL));
		Assert.That(result.Program.Globals.Single(global => global.Name == "Second").Bits, Is.EqualTo(1UL));
		Assert.That(result.Program.Globals.Single(global => global.Name == "Third").Bits, Is.EqualTo(2UL));
	}

	[Test]
	public void SupportsVoidRecoveryAndNestedValueBlocks()
	{
		var result = new CompilerService().Compile("""
			Result<void, u32> Check(bool ok) {
				if (ok) { return Ok(); }
				return Error(7);
			}
			enum Choice { A, B }
			u32 Answer(bool ok) {
				var value = <u32>1;
				do {
					try Check(ok);
					value = 2;
				} match {
					Error(u32 error) => { value = error; },
				};
				return match Choice.A {
					A => {
						var computed = if (ok) { yield value; } else { yield value + 1; };
						yield computed;
					},
					B => 0,
				};
			}
			const u32 Good = Answer(true);
			const u32 Bad = Answer(false);
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		Assert.That(result.Program!.Globals.Single(global => global.Name == "Good").Bits, Is.EqualTo(2UL));
		Assert.That(result.Program.Globals.Single(global => global.Name == "Bad").Bits, Is.EqualTo(8UL));
	}

	[Test]
	public void ReturnsFromFunctionRatherThanYielding()
	{
		var result = new CompilerService().Compile("""
			u32 Answer(bool stop) {
				return do {
					if (stop) { return 7; }
					yield <u32>42;
				} match { Ok(value) => value };
			}
			const u32 Good = Answer(false);
			const u32 Early = Answer(true);
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		Assert.That(result.Program!.Globals.Single(global => global.Name == "Good").Bits, Is.EqualTo(42UL));
		Assert.That(result.Program.Globals.Single(global => global.Name == "Early").Bits, Is.EqualTo(7UL));
	}

	[Test]
	public void NestedRecoveryOnlyHandlesErrorsFromItsBody()
	{
		var result = new CompilerService().Compile("""
			Result<u32, u32> Inner() { return Error(7); }
			Result<u32, i32> Outer() { return Error(8); }
			u32 Answer() {
				return do {
					yield do {
						yield try Inner();
					} match {
						Ok(value) => value,
						Error(u32 _) => try Outer(),
					};
				} match {
					Ok(value) => value,
					Error(i32 error) => (u32)error,
				};
			}
			const u32 Value = Answer();
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		Assert.That(result.Program!.Globals.Single(global => global.Name == "Value").Bits, Is.EqualTo(8UL));
	}

	[Test]
	public void RejectsInconsistentOuterMovesAndPartiallyEvaluatedArguments()
	{
		var result = new CompilerService().Compile("""
			Result<u32, u32> Read() { return Ok(1); }
			u32 Consume(move string first, u32 second) {
				_ = move first;
				return second;
			}
			u32 Test() {
				return do {
					yield Consume("owned", try Read());
				} match {
					Ok(value) => value,
					Error(u32 _) => 0,
				};
			}
			""");
		Assert.That(result.Diagnostics.Select(diagnostic => diagnostic.Code), Does.Contain("HP2001"));

		result = new CompilerService().Compile("""
			Result<void, u32> Check(bool ok) {
				if (ok) { return Ok(); }
				return Error(1);
			}
			void Test(bool ok) {
				var owned = "owned";
				do {
					try Check(ok);
					_ = move owned;
				} match { Error(u32 _) => {} };
			}
			""");
		Assert.That(result.Diagnostics.Select(diagnostic => diagnostic.Code), Does.Contain("HP2002"));
	}

	[Test]
	public void SupportsAllReturningVoidMatchStatements()
	{
		var result = new CompilerService().Compile("""
			enum Choice { A, B }
			void Answer(Choice choice) {
				match choice {
					A => do { return; } match {},
					B => return,
				};
			}
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
	}

	[TestCase("return do { yield <u32>1; } match {};")]
	[TestCase("return do { yield try Read(); } match { Ok(value) => value };")]
	[TestCase("return do { yield try Read(); } match { Ok(value) => value, Error(u32 _) => 0, Error(u32 _) => 0 };")]
	[TestCase("return do { yield try Read(); } match { Ok(value) => value, Error(i32 _) => 0 };")]
	[TestCase("return if (true) { yield <u32>1; } else {};")]
	[TestCase("yield <u32>1; return 0;")]
	public void RejectsInvalidOutcomes(string body)
	{
		var result = new CompilerService().Compile($$"""
			Result<u32, u32> Read() { return Ok(1); }
			u32 Test() { {{body}} }
			""");
		Assert.That(result.Succeeded, Is.False);
		Assert.That(result.Diagnostics, Is.Not.Empty);
	}
}
