using HotPotato.Compiler.Ir;
using HotPotato.Compiler.Types;
using HotPotato.Syntax;
using NUnit.Framework;

namespace HotPotato.Compiler.Tests;

public sealed class NativeBindingTests
{
	[TestCase("import Core.Bits; public u32 Count(u32 value) { return LeadingZeroCount(value); }")]
	[TestCase("public u32 Count(u32 value) { return Core.Bits.LeadingZeroCount(value); }")]
	public void ResolvesGeneratedCoreBinding(string source)
	{
		var result = new CompilerService().Compile(source);
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		var native = result.Program!.Functions.Single(function => function.ExternalEffects.HasValue);
		Assert.That(native.Name, Is.EqualTo("Core.Bits.LeadingZeroCount"));
		Assert.That(native.ReturnLayout, Is.EqualTo((PrimitiveType[])[PrimitiveType.U32]));
		Assert.That(native.Parameters.Single().Type, Is.EqualTo(PrimitiveType.U32));
		Assert.That(native.Blocks, Is.Empty);
		var call = result.Program.Functions.Single(function => function.Name == "Count")
			.Blocks.SelectMany(block => block.Instructions)
			.OfType<IrInstruction.Call>()
			.Single();
		Assert.That(call.Function, Is.EqualTo(native.Name));
	}

	[Test]
	public void CoreBindingIsAvailableToProjectsWithoutDependencyOrTarget()
	{
		var source =
			new ProjectSource(
				new SourceText("import Core.Bits; public u32 Count(u32 value) { return LeadingZeroCount(value); }",
					"src/main.hp"),
				"app",
				"App",
				"src/main.hp",
				new HashSet<string>());
		var result = new CompilerService().Compile([source]);
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		Assert.That(result.Program!.Functions.Any(function => function.Name == "Core.Bits.LeadingZeroCount"), Is.True);
	}

	[Test]
	public void RejectsUntrustedExternalDeclaration()
	{
		var result = new CompilerService().Compile("[Pure] public external u32 LeadingZeroCount(u32 value);");
		Assert.That(result.Diagnostics.Single().Message,
			Is.EqualTo("External functions must be declared in a native binding manifest."));
	}

	[Test]
	public void RejectsCompileTimeNativeCall()
	{
		var result = new CompilerService().Compile("const u32 Value = Core.Bits.LeadingZeroCount(<u32>1);");
		Assert.That(result.Diagnostics.Single().Message,
			Is.EqualTo("External functions cannot be evaluated at compile time."));
	}
}
