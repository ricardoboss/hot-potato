using NUnit.Framework;

namespace HotPotato.Compiler.Tests;

public sealed class InitializerTests
{
	[TestCase("[Initialize, NonBlocking] Result<void, E> Setup() { return Ok(); }", false)]
	[TestCase("[Initialize, NonBlocking] Result<void, void> Setup() { return Ok(); }", false)]
	[TestCase("[Initialize] Result<void, E> Setup() { return Ok(); }", true)]
	[TestCase("[Initialize, NonBlocking] Result<i32, E> Setup() { return Ok(1); }", true)]
	[TestCase("[Initialize, NonBlocking] Result<void, u32> Setup() { return Ok(); }", true)]
	[TestCase("[Initialize, NonBlocking] Result<void, E> Setup(u32 arg) { return Ok(); }", true)]
	public void ValidatesInitializerSignature(string method, bool invalid)
	{
		var source = "enum E { Bad } [Stateless] class Root { " + method + " }";
		var result = new CompilerService().Compile(source);
		Assert.That(result.Diagnostics.Any(diagnostic => diagnostic.Code == "HP2002"), Is.EqualTo(invalid));
	}

	[Test]
	public void RejectsDirectCallToInfallibleInitializer()
	{
		var result = new CompilerService().Compile("""
			[Stateless]
			class Root {
				[Initialize, NonBlocking]
				Result<void, void> Setup() { return Ok(); }
				void InvokeSetup() { _ = Setup(); }
			}
			""");
		Assert.That(result.Diagnostics.Any(diagnostic => diagnostic.Code == "HP2002"), Is.True);
	}

	[Test]
	public void RejectsDuplicateInitializers()
	{
		var result = new CompilerService().Compile("""
			enum E { Bad }
			[Stateless]
			class Root {
				[Initialize, NonBlocking]
				Result<void, E> Setup() { return Ok(); }
				[Initialize, NonBlocking]
				Result<void, E> Again() { return Ok(); }
			}
			""");
		Assert.That(result.Diagnostics.Select(diagnostic => diagnostic.Code), Does.Contain("HP2003"));
	}
}
