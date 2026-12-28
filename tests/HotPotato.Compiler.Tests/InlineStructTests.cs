using HotPotato.Compiler.Types;
using NUnit.Framework;

namespace HotPotato.Compiler.Tests;

public sealed class InlineStructTests
{
	[Test]
	public void SpecializesNestedStructValuesAndCopiesByValue()
	{
		var source = File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory,
			"Examples",
			"generics",
			"InlineStructs.hp"));
		var result = new CompilerService().Compile(source + "\nconst i32 Value = Answer();");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		Assert.That(result.Program!.Globals.Single(global => global.Name == "Value").Bits, Is.EqualTo(42UL));
		PrimitiveType[] layout = [PrimitiveType.U8, PrimitiveType.U8, PrimitiveType.U8, PrimitiveType.I16];
		Assert.That(result.Program.Functions.Single(function => function.Name == "Make").ReturnLayout,
			Is.EqualTo(layout));
	}

	[TestCase("struct A { public i32 X; } struct B { public i32 X; } B F() { return new A(); }", "HP2002")]
	[TestCase("struct A { public A Self; }", "HP2002")]
	[TestCase("struct A { i32 X; } i32 F() { var a = new A(); return a.X; }", "HP2004")]
	[TestCase("struct A { public i32 X { get; init; } } i32 F() { var a = new A(); a.X = 1; return a.X; }",
		"HP2004")]
	[TestCase("struct A { public i32 X; } i32 F() { const A a = new A(); a.X = 1; return a.X; }", "HP2009")]
	[TestCase("struct A<T> { public T X; } A<i32, i16> F() { return new A<i32, i16>(); }", "HP2005")]
	public void RejectsInvalidCompositePrograms(string source, string code)
	{
		var result = new CompilerService().Compile(source);
		Assert.That(result.Diagnostics.Select(diagnostic => diagnostic.Code), Does.Contain(code));
	}
}
