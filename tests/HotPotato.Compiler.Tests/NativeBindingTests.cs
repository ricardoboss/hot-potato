using HotPotato.Compiler.Ir;
using HotPotato.Compiler.Types;
using NUnit.Framework;

namespace HotPotato.Compiler.Tests;

public sealed class NativeBindingTests
{
	[TestCase("import Core.Bytes; public u8 At(borrow string value, u32 index) { return StringByteAt(value, index); }")]
	[TestCase("public u8 At(borrow string value, u32 index) { return Core.Bytes.StringByteAt(value, index); }")]
	public void ResolvesGeneratedCoreBinding(string source)
	{
		var result = new CompilerService().Compile(source);
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		var native = result.Program!.Functions.Single(function => function.ExternalEffects.HasValue);
		Assert.That(native.Name, Is.EqualTo("Core.Bytes.StringByteAt"));
		Assert.That(native.ReturnLayout, Is.EqualTo((PrimitiveType[])[PrimitiveType.U8]));
		Assert.That(native.Parameters.Select(parameter => parameter.Type), Is.EqualTo([PrimitiveType.StringHandle, PrimitiveType.U32]));
		Assert.That(native.Blocks, Is.Empty);
		var call = result.Program.Functions.Single(function => function.Name == "At")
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
				new("import Core.Bytes; public u8 At(borrow string value, u32 index) { return StringByteAt(value, index); }",
					"src/main.hp"),
				"app",
				"App",
				"src/main.hp",
				new HashSet<string>());
		var result = new CompilerService().Compile([source]);
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		Assert.That(result.Program!.Functions.Any(function => function.Name == "Core.Bytes.StringByteAt"), Is.True);
	}

	[Test]
	public void RejectsUntrustedExternalDeclaration()
	{
		var result = new CompilerService().Compile("[Pure] public external u32 Untrusted(u32 value);");
		Assert.That(result.Diagnostics.Single().Message,
			Is.EqualTo("External functions must be declared in a native binding manifest."));
	}

	[Test]
	public void RejectsCompileTimeNativeCall()
	{
		var result = new CompilerService().Compile("u32 Evaluate() { _ = Core.Bytes.Create(1, 0); return 42; } const u32 Value = Evaluate();");
		Assert.That(result.Diagnostics.Single().Message,
			Is.EqualTo("External functions cannot be evaluated at compile time."));
	}
}
