using NUnit.Framework;

namespace HotPotato.Compiler.Tests;

public sealed class ComponentKeyTests
{
	[TestCase("new ValueKey<u32>(1)", true)]
	[TestCase("new ValueKey<i32>(1)", true)]
	[TestCase("new ValueKey<Point>(new Point { X = 1, Y = 2 })", true)]
	[TestCase("null", true)]
	[TestCase("1", false)]
	[TestCase("new ValueKey<u32>()", false)]
	[TestCase("new ValueKey<List<u32>>(new List<u32>())", false)]
	public void ValidatesTypedOptionalKey(string expression, bool valid)
	{
		var result = new CompilerService().Compile("import Core.Components; " +
			"struct Point { public u16 X; public u8 Y; } " +
			"class Label : StatelessComponent { " +
			"protected override List<ComponentDescription> DescribeChildren() { return []; } } " +
			$"[EntryPoint, NonBlocking] public ComponentDescription Start() {{ return new Label {{ Key = {expression} }}; }}");
		Assert.That(result.Succeeded, Is.EqualTo(valid), string.Join(Environment.NewLine, result.Diagnostics));
	}

	[Test]
	public void RejectsRedeclaringInheritedKeyProperty()
	{
		var result = new CompilerService().Compile("""
			import Core.Components;
			class Label : StatelessComponent {
			    public u32 Key { get; init; } = 1;
			    protected override List<ComponentDescription> DescribeChildren() { return []; }
			}
			""");
		Assert.That(result.Diagnostics.Any(diagnostic => diagnostic.Message.Contains("Key is inherited")), Is.True);
	}
}
