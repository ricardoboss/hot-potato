using HotPotato.Compiler.Types;
using HotPotato.Syntax;
using NUnit.Framework;

namespace HotPotato.Compiler.Tests;

public sealed class ResourceLimitTests
{
	[Test]
	public void RejectsDefiniteLocalAndStackFloorViolations()
	{
		var result = Compile("public u64 Read(u64 value, u64 offset) { return value + offset; }",
			new Dictionary<ApplicationResourceLimit, uint>
			{
				[ApplicationResourceLimit.LocalBytes] = 8,
				[ApplicationResourceLimit.StackValues] = 1,
			});
		Assert.That(result.Succeeded, Is.False);
		Assert.That(result.Diagnostics.Count(diagnostic => diagnostic.Code == "HP2013"), Is.GreaterThanOrEqualTo(2));
		Assert.That(result.Diagnostics.All(diagnostic => !diagnostic.IsWarning), Is.True);
		Assert.That(result.Program, Is.Null);
	}

	[Test]
	public void WarnsForEventFanOutWithoutPreventingCompilation()
	{
		var result = Compile("""
			import Core.Components;
			import Core.Events;
			class Sensor : StatelessComponent { public event u32 Changed; }
			class Root : StatelessComponent {
			    [NonBlocking] void First(u32 value) {}
			    [NonBlocking] void Second(u32 value) {}
			    protected override List<ComponentDescription> DescribeChildren() {
			        return [new Sensor { Changed = Event<u32>.Connect(First).Connect(Second) }];
			    }
			}
			[EntryPoint, NonBlocking] public ComponentDescription Start() { return new Root(); }
			""",
			new Dictionary<ApplicationResourceLimit, uint>
			{
				[ApplicationResourceLimit.EventSubscriptions] = 1,
				[ApplicationResourceLimit.EventHandlers] = 1,
			});
		Assert.That(result.Succeeded, Is.True, string.Join(Environment.NewLine, result.Diagnostics));
		Assert.That(result.Diagnostics, Has.Count.EqualTo(2));
		Assert.That(result.Diagnostics.All(diagnostic => diagnostic.Code == "HP2014" && diagnostic.IsWarning), Is.True);
		Assert.That(result.Program!.ResourceLimits[ApplicationResourceLimit.EventHandlers], Is.EqualTo(1));
	}

	private static CompilationResult Compile(string text, IReadOnlyDictionary<ApplicationResourceLimit, uint> limits)
	{
		var source = new ProjectSource(new SourceText(text, "Main.hp"), "example", "Example", "Main.hp",
			new HashSet<string>());
		return new CompilerService().Compile([source], limits);
	}
}
