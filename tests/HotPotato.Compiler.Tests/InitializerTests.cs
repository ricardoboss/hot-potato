using NUnit.Framework;

namespace HotPotato.Compiler.Tests;

public sealed class InitializerTests
{
	[TestCase("E", "public override Result<void, E> Initialize() { return Ok(); }", false)]
	[TestCase("void", "public override Result<void, void> Initialize() { return Ok(); }", false)]
	[TestCase("E", "public Result<void, E> Initialize() { return Ok(); }", true)]
	[TestCase("E", "public override Result<i32, E> Initialize() { return Ok(1); }", true)]
	[TestCase("u32", "public override Result<void, u32> Initialize() { return Ok(); }", true)]
	[TestCase("E", "public override Result<void, E> Initialize(u32 arg) { return Ok(); }", true)]
	public void ValidatesInitializerSignature(string errorType, string method, bool invalid)
	{
		var source = "import Core.Components; enum E { Bad } class Root : StatefulComponent<RootState> {} " +
		             $"class RootState : ComponentState<Root, {errorType}> {{ " +
		             "protected override List<ComponentDescription> DescribeChildren() { return []; } " +
		             method +
		             " }";
		var result = new CompilerService().Compile(source);
		Assert.That(result.Diagnostics.Any(diagnostic => diagnostic.Code == "HP2002"), Is.EqualTo(invalid));
	}

	[Test]
	public void RejectsDirectCallToInfallibleInitializer()
	{
		var result = new CompilerService().Compile("""
			import Core.Components;
			class Root : StatefulComponent<RootState> {}
			class RootState : ComponentState<Root, void> {
			    protected override List<ComponentDescription> DescribeChildren() { return []; }
			    void InvokeInitialize() { _ = Initialize(); }
			}
			""");
		Assert.That(result.Diagnostics.Any(diagnostic => diagnostic.Code == "HP2002"), Is.True);
	}

	[Test]
	public void RejectsDuplicateInitializers()
	{
		var result = new CompilerService().Compile("""
			import Core.Components;
			enum E { Bad }
			class Root : StatefulComponent<RootState> {}
			class RootState : ComponentState<Root, E> {
			    protected override List<ComponentDescription> DescribeChildren() { return []; }
			    public override Result<void, E> Initialize() { return Ok(); }
			    public override Result<void, E> Initialize() { return Ok(); }
			}
			""");
		Assert.That(result.Diagnostics.Any(diagnostic => diagnostic.Message.Contains("Function overloads")), Is.True);
	}

	[TestCase("E", "E", "[NonBlocking]", "InitializationFailed = Failed", true)]
	[TestCase("E", "Other", "[NonBlocking]", "InitializationFailed = Failed", false)]
	[TestCase("void", "E", "[NonBlocking]", "InitializationFailed = Failed", false)]
	[TestCase("Payload", "Payload", "[NonBlocking]", "InitializationFailed = Failed", false)]
	[TestCase("E", "E", "", "InitializationFailed = Failed", false)]
	[TestCase("E", "E", "[NonBlocking]", "InitializationFailed = Missing", false)]
	[TestCase("E", "E", "[NonBlocking]", "InitializationFailed = Failed, InitializationFailed = Failed", false)]
	public void ValidatesInferredChildFailureCallback(
		string errorType,
		string parameterType,
		string attributes,
		string wiring,
		bool valid)
	{
		var result = new CompilerService().Compile($$"""
			import Core.Components;
			enum E { Bad }
			enum Other { Bad }
			enum Payload { Bad(u32 code) }
			class Root : StatefulComponent<RootState> {}
			class RootState : ComponentState<Root, void> {
			    protected override List<ComponentDescription> DescribeChildren() {
			        return [new Child { {{wiring}} }];
			    }
			    {{attributes}}
			    void Failed({{parameterType}} error) {}
			}
			class Child : StatefulComponent<ChildState> {}
			class ChildState : ComponentState<Child, {{errorType}}> {}
			[EntryPoint, NonBlocking]
			public ComponentDescription Start() { return new Root(); }
			""");
		Assert.That(result.Succeeded, Is.EqualTo(valid), string.Join("\n", result.Diagnostics));

		if (errorType == "Payload")
			Assert.That(result.Diagnostics.Any(diagnostic =>
				diagnostic.Message.Contains("payload-carrying error enums")), Is.True);
	}
}
