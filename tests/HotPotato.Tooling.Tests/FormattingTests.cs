using HotPotato.Syntax;
using HotPotato.Tooling.Formatting;
using NUnit.Framework;
using HotPotato.Tests;

namespace HotPotato.Tooling.Tests;

public sealed class FormattingTests
{
	[Test]
	public void NormalizesWhitespaceAndIndentation()
	{
		const string input = "i32 F( i32 a,i32 b){\nreturn a+b;\n}";
		const string expected = "i32 F(i32 a, i32 b) {\n    return a + b;\n}";
		var service = new HotPotatoParserService();
		Assert.That(SourceFormatter.Format(service.Parse(input)), Is.EqualTo(expected));
		Assert.That(SourceFormatter.Format(service.Parse(expected)), Is.EqualTo(expected));
	}

	[Test]
	public void IndentsUnbracedControlFlowBodies()
	{
		const string input = """
			void F() {
			if (ready)
			// wait for the next update
			if (pending)
			return;
			else
			Update();
			else if (active)
			Update();
			else {
			Reset();
			}
			while (pending)
			Update();
			for (i = 0; i < 10; i++)
			Update();
			foreach (var item in items)
			Update();
			Finish();
			}
			""";
		const string expected = """
			void F() {
			    if (ready)
			        // wait for the next update
			        if (pending)
			            return;
			        else
			            Update();
			    else if (active)
			        Update();
			    else {
			        Reset();
			    }
			    while (pending)
			        Update();
			    for (i = 0; i < 10; i++)
			        Update();
			    foreach (var item in items)
			        Update();
			    Finish();
			}
			""";
		var service = new HotPotatoParserService();
		Assert.That(SourceFormatter.Format(service.Parse(input)), Is.EqualTo(expected));
		Assert.That(SourceFormatter.Format(service.Parse(expected)), Is.EqualTo(expected));
	}

	[Test]
	public void PreservesTypedLiteralsGenericsAndComments()
	{
		const string input = "u8 F(){\n// keep  this\nreturn G<u8>(<u8> 1);\n}";
		const string expected = "u8 F() {\n    // keep  this\n    return G<u8>(<u8>1);\n}";
		Assert.That(SourceFormatter.Format(new HotPotatoParserService().Parse(input)), Is.EqualTo(expected));
	}

	[Test]
	public void FormatsNestedCallableTypes()
	{
		const string input = "void Apply(void Function (i32 Function (Screen)) callback){}";
		const string expected = "void Apply(void Function(i32 Function(Screen)) callback) {}";
		Assert.That(SourceFormatter.Format(new HotPotatoParserService().Parse(input)), Is.EqualTo(expected));
	}

	[Test]
	public void KeepsShiftCharactersAdjacent()
	{
		const string input = "u8 F(){return Read<Box<u8>>(buffer)>><u8>2;}";
		const string expected = "u8 F() { return Read<Box<u8>>(buffer) >> <u8>2; }";
		Assert.That(SourceFormatter.Format(new HotPotatoParserService().Parse(input)), Is.EqualTo(expected));
	}

	[TestCase("&=")]
	[TestCase("|=")]
	[TestCase("^=")]
	[TestCase("<<=")]
	[TestCase(">>=")]
	public void KeepsCompoundAssignmentAdjacent(string op)
	{
		var input = $"void F(){{value{op}<u8>2;}}";
		var expected = $"void F() {{ value {op} <u8>2; }}";
		Assert.That(SourceFormatter.Format(new HotPotatoParserService().Parse(input)), Is.EqualTo(expected));
	}

	[Test]
	public void FormatsStandaloneIncrements()
	{
		const string input = "void F(){++ i;i --;for(i=0;i<10;i ++) {}}";
		const string expected = "void F() { ++i; i--; for (i = 0; i < 10; i++) {} }";
		Assert.That(SourceFormatter.Format(new HotPotatoParserService().Parse(input)), Is.EqualTo(expected));
	}

	[Test]
	public void RefusesInvalidSyntax() =>
		Assert.That(SourceFormatter.Format(new HotPotatoParserService().Parse("i32 F(){ return 1 }")), Is.Null);

	private static IEnumerable<TestCaseData> Examples() =>
		ExampleFixtures.Cases(nameof(EveryExampleFormatsIdempotently));

	[TestCaseSource(nameof(Examples))]
	public void EveryExampleFormatsIdempotently(string path)
	{
		var service = new HotPotatoParserService();
		var formatted = SourceFormatter.Format(service.Parse(File.ReadAllText(path)));
		Assert.That(formatted, Is.Not.Null);
		var reparsed = service.Parse(formatted!);
		Assert.That(reparsed.Succeeded, Is.True);
		Assert.That(SourceFormatter.Format(reparsed), Is.EqualTo(formatted));
	}
}
