using System.Security.Cryptography;
using System.Text;
using HotPotato.Compiler.Semantics;
using HotPotato.Grammar;
using HotPotato.Syntax;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Caching;

internal sealed class CompilationCacheKeys
{
	private readonly Dictionary<string, (byte[] Hash, string[] Dependencies)> packages;
	private readonly byte[] sdkHash;

	public CompilationCacheKeys(IReadOnlyList<(AstNode Ast, ProjectSource Project)> units,
		IReadOnlyList<(AstNode Ast, ProjectSource Project)> sdk)
	{
		packages = units.GroupBy(unit => unit.Project.Package, StringComparer.Ordinal).ToDictionary(
			group => group.Key,
			group => (Hash(writer =>
				{
					foreach (var (ast, project) in group)
					{
						WriteSourceIdentity(writer, project);
						WriteDependencies(writer, project);
						WriteDeclaration(writer, ast);
					}
				}),
				group.SelectMany(unit => unit.Project.Dependencies).Distinct(StringComparer.Ordinal).ToArray()),
			StringComparer.Ordinal);
		sdkHash = Hash(writer =>
		{
			foreach (var (_, project) in sdk)
			{
				WriteSourceIdentity(writer, project);
				writer.Write(project.Source.Text);
			}
		});
	}

	public static string Identity(ProjectSource source) =>
		Convert.ToHexString(Hash(writer => WriteSourceIdentity(writer, source)));

	public byte[] Key(ProjectSource source, IReadOnlyList<FunctionSymbol> functions)
	{
		var visible = new HashSet<string>(StringComparer.Ordinal);
		Visit(source.Package);
		foreach (var function in functions)
		{
			if (function.Component is not { } component)
				continue;

			if (component.Scope is { } scope)
				Visit(scope.Source.Package);

			if (component.StateScope is { } state)
				Visit(state.Source.Package);
		}

		return Hash(writer =>
		{
			writer.Write("Hot Potato IR cache 1");
			writer.Write(typeof(CompilerService).Module.ModuleVersionId.ToByteArray());
			writer.Write(typeof(HotPotatoParserService).Module.ModuleVersionId.ToByteArray());
			writer.Write(typeof(HotPotatoParser).Module.ModuleVersionId.ToByteArray());
			writer.Write(sdkHash);
			WriteSourceIdentity(writer, source);
			writer.Write(source.Source.Text);
			writer.Write(functions.Count);
			foreach (var function in functions)
				writer.Write(function.Name);

			writer.Write(visible.Count);
			foreach (var package in visible.Order(StringComparer.Ordinal))
			{
				writer.Write(package);
				var found = packages.TryGetValue(package, out var value);
				writer.Write(found);
				if (found)
					writer.Write(value.Hash);
			}
		});

		void Visit(string package)
		{
			if (!visible.Add(package) || !packages.TryGetValue(package, out var value))
				return;

			foreach (var dependency in value.Dependencies)
				Visit(dependency);
		}
	}

	private static void WriteSourceIdentity(BinaryWriter writer, ProjectSource source)
	{
		writer.Write(source.Package);
		writer.Write(source.Namespace);
		writer.Write(source.RelativePath);
		writer.Write(source.Source.Path ?? "");
	}

	private static void WriteDependencies(BinaryWriter writer, ProjectSource source)
	{
		writer.Write(source.Dependencies.Count);
		foreach (var dependency in source.Dependencies.Order(StringComparer.Ordinal))
			writer.Write(dependency);
	}

	private static void WriteDeclaration(BinaryWriter writer, AstNode node)
	{
		writer.Write((int)node.Kind);
		writer.Write(node.Value is not null);
		if (node.Value is not null)
			writer.Write(node.Value);

		if (node.Kind is AstKind.Function or AstKind.Constructor)
		{
			var declarationChildren = node.Children.Where(child => child.Kind != AstKind.Block).ToArray();
			writer.Write(declarationChildren.Length);
			foreach (var child in declarationChildren)
				WriteDeclaration(writer, child);

			return;
		}

		writer.Write(node.Children.Count);
		foreach (var child in node.Children)
			WriteDeclaration(writer, child);
	}

	private static byte[] Hash(Action<BinaryWriter> write)
	{
		using var bytes = new MemoryStream();
		using var writer = new BinaryWriter(bytes, Encoding.UTF8, leaveOpen: true);
		write(writer);
		writer.Flush();

		return SHA256.HashData(bytes.GetBuffer().AsSpan(0, checked((int)bytes.Length)));
	}
}
