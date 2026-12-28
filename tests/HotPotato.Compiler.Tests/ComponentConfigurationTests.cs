using NUnit.Framework;

namespace HotPotato.Compiler.Tests;

public sealed class ComponentConfigurationTests
{
	[TestCase("public u32 Value { get; set; } = 1;", "new Root()")]
	[TestCase("public u32 Value { get; init; }", "new Root()")]
	[TestCase("u32 Value { get; init; } = 1;", "new Root { Value = 2 }")]
	[TestCase("public u32 Value { get; init; } = 1;", "new Root { Value = 2, Value = 3 }")]
	public void RejectsInvalidConfiguration(string property, string construction)
	{
		var result = new CompilerService().Compile("import Core.Components; class Root : StatelessComponent { " +
			property + " protected override List<ComponentDescription> DescribeChildren() { return []; } } " +
			$"[EntryPoint, NonBlocking] public ComponentDescription Start() {{ return {construction}; }}");
		Assert.That(result.Succeeded, Is.False);
	}

	[TestCase("if (value > 0) { Value = value; }", "not initialized")]
	[TestCase("Value = Value + value;", "not initialized")]
	public void DetectsIncompleteConstructorPaths(string body, string message)
	{
		var result = new CompilerService().Compile("import Core.Components; class Root : StatelessComponent { " +
			"public u32 Value { get; init; } " +
			$"public Root(u32 value) {{ {body} }} " +
			"protected override List<ComponentDescription> DescribeChildren() { return []; } }");
		Assert.That(result.Diagnostics.Any(diagnostic => diagnostic.Message.Contains(message)), Is.True);
	}

	[Test]
	public void RejectsConfigurationMutationAfterConstruction()
	{
		var result = new CompilerService().Compile("""
			import Core.Components;
			class Root : StatefulComponent<State> { public u32 Value { get; init; } = 1; }
			class State : ComponentState<Root, void> {
			    protected override List<ComponentDescription> DescribeChildren() { return []; }
			    void Invalid() { Description.Value = 2; }
			}
			""");
		Assert.That(result.Diagnostics.Any(diagnostic => diagnostic.Message.Contains("read-only")), Is.True);
	}

	[TestCase("Description;", "HP2008", "not a valid statement")]
	[TestCase("Description.Value;", "HP2008", "not a valid statement")]
	[TestCase("_ = Description;", "HP2001", "Whole component description value access")]
	[TestCase("_ = Missing;", "HP2004", "Unknown identifier 'Missing'")]
	public void DistinguishesDescriptionAccessFromInvalidStatementsAndUnknownNames(
		string statement,
		string code,
		string message)
	{
		var result = new CompilerService().Compile($$"""
			import Core.Components;
			class Root : StatefulComponent<State> { public u32 Value { get; init; } = 1; }
			class State : ComponentState<Root, void> {
			    void Tick() { {{statement}} }
			}
			""");
		Assert.That(result.Diagnostics.Any(diagnostic =>
			diagnostic.Code == code && diagnostic.Message.Contains(message)),
			Is.True, string.Join(Environment.NewLine, result.Diagnostics));
	}

	[Test]
	public void ConstructorIsNotARegularFunction()
	{
		var result = new CompilerService().Compile("""
			import Core.Components;
			class Root : StatelessComponent {
			    public u32 Value { get; init; }
			    public Root(u32 value) { Value = value; }
			    protected override List<ComponentDescription> DescribeChildren() { return []; }
			}
			void Invalid() { Root(1); }
			""");
		Assert.That(result.Diagnostics.Any(diagnostic => diagnostic.Message.Contains("Unknown function")),
			Is.True, string.Join(Environment.NewLine, result.Diagnostics));
	}
}
