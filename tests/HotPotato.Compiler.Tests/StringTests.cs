using HotPotato.Compiler.Ir;
using HotPotato.Compiler.Types;
using NUnit.Framework;

namespace HotPotato.Compiler.Tests;

public sealed class StringTests
{
	[Test]
	public void BindsLiteralAndCloneWithOwnedCleanup()
	{
		var compilation = new CompilerService().Compile(
			"""public u32 Run() { var text = "\u00e4"; var clone = text.Clone(); return clone.ByteLength; }""");
		Assert.That(compilation.Diagnostics, Is.Empty, string.Join(Environment.NewLine, compilation.Diagnostics));
		var instructions = compilation.Program!.Functions.SelectMany(function => function.Blocks)
			.SelectMany(block => block.Instructions)
			.ToArray();
		var literal = instructions.OfType<IrInstruction.NewString>().Single();
		Assert.That(literal.Target.Type, Is.EqualTo(PrimitiveType.StringHandle));
		Assert.That(literal.Text, Is.EqualTo("\u00e4"));
		Assert.That(instructions.OfType<IrInstruction.CloneString>().Count(), Is.EqualTo(1));
		Assert.That(instructions.OfType<IrInstruction.ReleaseString>().Count(), Is.EqualTo(2));
	}

	[TestCase("void F(borrow mutable string text) {}", "immutable")]
	[TestCase("""public u32 F() { var text = "a"; var copy = text; return copy.ByteLength; }""", "move")]
	[TestCase("""[NoAlloc] public u32 F() { var text = "a"; return text.ByteLength; }""", "NoAlloc")]
	public void RejectsInvalidStringOwnershipAndEffects(string source, string message)
	{
		var result = new CompilerService().Compile(source);
		Assert.That(result.Diagnostics.Any(diagnostic =>
				diagnostic.Message.Contains(message, StringComparison.OrdinalIgnoreCase)),
			Is.True,
			string.Join(Environment.NewLine, result.Diagnostics));
	}
}
