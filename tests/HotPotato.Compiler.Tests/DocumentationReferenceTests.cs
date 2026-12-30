using HotPotato.Syntax;
using HotPotato.Syntax.Ast;
using NUnit.Framework;

namespace HotPotato.Compiler.Tests;

public sealed class DocumentationReferenceTests
{
	[Test]
	public void ResolvesParametersImportsAndQualifiedNamesWithoutExposingPrivateDeclarations()
	{
		var source = Source("Main.hp", "main", "App", """
			import Shared;
			/// References [width], [Example], [Read], [Missing].
			public u32 Run(u32 width) { return width; }
			""", ["library"]);
		var library = Source("Library.hp", "library", "Shared", """
			public struct Example { public u32 Value; }
			public u32 Read() { return 1; }
			internal u32 Hidden() { return 2; }
			""", []);
		var entries = new CompilerService().ResolveDocumentationReferences([source, library],
			"Main.hp", _ => ["width", "Example", "Example.Value", "Read", "Shared.Read", "Hidden", "Missing"]);
		var entry = entries.Single();
		Assert.Multiple(() =>
		{
			Assert.That(entry.References["width"]?.Path, Is.EqualTo("Main.hp"));
			Assert.That(entry.References["width"]?.Start,
				Is.EqualTo(source.Source.Text.IndexOf("u32 width", StringComparison.Ordinal)));
			Assert.That(entry.References["Example"]?.Path, Is.EqualTo("Library.hp"));
			Assert.That(entry.References["Example.Value"]?.Path, Is.EqualTo("Library.hp"));
			Assert.That(entry.References["Read"], Is.EqualTo(entry.References["Shared.Read"]));
			Assert.That(entry.References["Read"]?.Path, Is.EqualTo("Library.hp"));
			Assert.That(entry.References["Hidden"], Is.Null);
			Assert.That(entry.References["Missing"], Is.Null);
			Assert.That(source.Source.Text[entry.Comment.Start..(entry.Comment.Start + entry.Comment.Length)],
				Does.StartWith("/// References"));
		});
	}

	[Test]
	public void ResolvesTypeParametersAndMembersInTheirLexicalScope()
	{
		var source = Source("Box.hp", "main", "App", """
			public abstract class Box<T>
			{
				protected virtual void Reset() {}
				/// Uses [T], [size], and [Reset].
				public abstract u32 Read(u32 size);
			}
			""", []);
		var entry = new CompilerService().ResolveDocumentationReferences([source], "Box.hp",
			_ => ["T", "size", "Reset", "Box", "Unknown"]).Single();
		Assert.Multiple(() =>
		{
			foreach (var name in new[] { "T", "size", "Reset", "Box", })
				Assert.That(entry.References[name]?.Path, Is.EqualTo("Box.hp"), name);

			Assert.That(entry.References["Unknown"], Is.Null);
		});
	}

	[Test]
	public void SdkDocumentationResolvesParametersAndRelativeQualifiedReferences()
	{
		var compiler = new CompilerService();
		var timer = compiler.ResolveDocumentationReferences([], "sdk/Core.Timers.hp",
			_ => ["Timer.Create", "Core.Timers.Timer.Create"]).Single(entry => entry.Declaration is { Kind: AstKind.Struct, Value: "Timer" });
		var factory = compiler.ResolveDocumentationReferences([], "sdk/Core.Timers.Timer.hp",
			_ => ["coalesce"]).Single(entry => entry.Declaration.Value == "Create");
		Assert.Multiple(() =>
		{
			Assert.That(timer.References["Timer.Create"]?.Path, Is.EqualTo("sdk/Core.Timers.Timer.hp"));
			Assert.That(timer.References["Timer.Create"], Is.EqualTo(timer.References["Core.Timers.Timer.Create"]));
			Assert.That(factory.References["coalesce"]?.Path, Is.EqualTo("sdk/Core.Timers.Timer.hp"));
		});
	}

	[Test]
	public void ResolvesQualificationRelativeToImportedNamespaces()
	{
		var source = Source("Main.hp", "main", "App", """
			import Core.Timers;
			import Core;
			/// Links.
			public u32 Run() { return 1; }
			""", []);
		var entry = new CompilerService().ResolveDocumentationReferences([source], "Main.hp",
			_ => ["Timer.Create", "Timers.Timer.Create", "Core.Timers.Timer.Create"]).Single();
		Assert.Multiple(() =>
		{
			Assert.That(entry.References["Timer.Create"]?.Path, Is.EqualTo("sdk/Core.Timers.Timer.hp"));
			Assert.That(entry.References["Timer.Create"], Is.EqualTo(entry.References["Timers.Timer.Create"]));
			Assert.That(entry.References["Timer.Create"], Is.EqualTo(entry.References["Core.Timers.Timer.Create"]));
		});
	}

	[Test]
	public void RejectsAmbiguousRelativeQualification()
	{
		var source = Source("Main.hp", "main", "App", """
			import One;
			import Two;
			/// Links.
			public u32 Run() { return 1; }
			""", ["library"]);
		var one = Source("One.hp", "library", "One.Widget", "public u32 Read() { return 1; }", []);
		var two = Source("Two.hp", "library", "Two.Widget", "public u32 Read() { return 2; }", []);
		var entry = new CompilerService().ResolveDocumentationReferences([source, one, two], "Main.hp",
			_ => ["Widget.Read", "One.Widget.Read"]).Single();
		Assert.Multiple(() =>
		{
			Assert.That(entry.References["Widget.Read"], Is.Null);
			Assert.That(entry.References["One.Widget.Read"]?.Path, Is.EqualTo("One.hp"));
		});
	}

	private static ProjectSource Source(string path, string package, string ns, string text, string[] dependencies) =>
		new(new SourceText(text, path), package, ns, path, dependencies.ToHashSet());
}
