using System.Text;
using System.Text.Json;
using HotPotato.Syntax;
using HotPotato.Syntax.Ast;
using HotPotato.Tooling;

namespace HotPotato.Website.Content;

internal static class SdkReference
{
	private sealed record Module(string Namespace, string? Target, SourceText Source, AstNode Root)
	{
		public IReadOnlyList<string> Imports => [.. Root.Children.Where(node => node.Kind == AstKind.Import)
			.Select(node => node.Value!)];
	}

	private sealed record Symbol(Module Module, AstNode Declaration, AstNode? Owner = null)
	{
		public string Name => Declaration.Value!;
		public string QualifiedName => Module.Namespace + "." +
			(Owner is null ? Name : Owner.Value + "." + Name);
		public string Anchor => "sdk-" + (Module.Target is null ? "" : Module.Target + "-") +
			Module.Namespace + "." + (Owner is null ? Name : Owner.Value + "--" + Name);
	}

	public static string Markdown(string repository)
	{
		var output = new StringBuilder("""
			---
			title: SDK API reference
			description: Public Hot Potato SDK namespaces, signatures, ownership and error contracts.
			---

			Import the namespace in each source file that uses its types or functions. Core declarations are available
			for every target; device declarations require the corresponding target. Signatures are generated from the
			actual SDK sources. Schedule blocking external functions through `Job.Schedule`.

			""");
		_ = output.AppendLine();
		var sdk = Path.Combine(repository, "sdk");
		var modules = Directory.GetFiles(sdk, "*.hp").Order(StringComparer.Ordinal)
			.Select(file => ReadModule(file, null)).ToList();

		var targets = Path.Combine(sdk, "targets");
		foreach (var manifest in Directory.GetFiles(targets, "*.json").Order(StringComparer.Ordinal))
		{
			using var json = JsonDocument.Parse(File.ReadAllText(manifest));
			var target = json.RootElement.GetProperty("id").GetString()!;
			foreach (var declaration in json.RootElement.GetProperty("declarations").EnumerateArray())
				modules.Add(ReadModule(Path.Combine(targets, target, declaration.GetString() + ".hp"), target));
		}

		var symbols = modules.SelectMany(module => module.Root.Children
				.Where(node => node.Value is not null && node.Kind != AstKind.Import)
				.SelectMany(node => new[] { new Symbol(module, node), }
					.Concat(DeclarationText.Members(node).Select(member => new Symbol(module, member, node)))))
			.ToArray();
		foreach (var module in modules)
			AppendModule(output, module, symbols);

		return output.ToString();
	}

	public static string TargetsMarkdown(string repository)
	{
		var output = new StringBuilder("""
			---
			title: Supported targets
			description: Targets supplied by this Hot Potato SDK release.
			---

			The core SDK is available for applications without a hardware target. Select a target in the project
			manifest to access its device declarations.

			""");
		var targets = Path.Combine(repository, "sdk", "targets");
		foreach (var manifest in Directory.GetFiles(targets, "*.json").Order(StringComparer.Ordinal))
		{
			using var json = JsonDocument.Parse(File.ReadAllText(manifest));
			var target = json.RootElement.GetProperty("id").GetString()!;
			_ = output.AppendLine($"## {target}");
			_ = output.AppendLine();
			_ = output.AppendLine("Provided namespaces:");
			_ = output.AppendLine();
			foreach (var declaration in json.RootElement.GetProperty("declarations").EnumerateArray())
				_ = output.AppendLine($"- `{declaration.GetString()}`");

			_ = output.AppendLine();
		}
		_ = output.AppendLine("See the [SDK API reference](/reference/sdk/) for declarations and signatures.");

		return output.ToString();
	}

	private static Module ReadModule(string file, string? target)
	{
		var parsed = new HotPotatoParserService().Parse(File.ReadAllText(file), file);
		if (AstBuilder.Build(parsed) is not { } ast)
			throw new InvalidOperationException($"Cannot document SDK source: {file}.");

		return new(Path.GetFileNameWithoutExtension(file), target, parsed.Source, ast);
	}

	private static void AppendModule(StringBuilder output, Module module, IReadOnlyList<Symbol> symbols)
	{
		var declarations = symbols.Where(symbol => symbol.Module == module && symbol.Owner is null &&
			DeclarationText.IsPublic(symbol.Declaration)).ToArray();
		if (declarations.Length == 0)
			return;

		_ = output.AppendLine($"## {module.Namespace}");
		_ = output.AppendLine();
		_ = output.AppendLine(module.Target is null ? "Core SDK." : $"Target: `{module.Target}`.");
		_ = output.AppendLine();
		foreach (var symbol in declarations)
		{
			var comment = DocumentationComment.Read(module.Source, symbol.Declaration);
			if (comment.Length == 0)
				throw new InvalidOperationException($"Missing SDK documentation: {symbol.QualifiedName}.");

			_ = output.AppendLine($"### {symbol.Name} {{#{symbol.Anchor}}}");
			_ = output.AppendLine();
			_ = output.AppendLine(Render(comment, symbol, symbols));
			_ = output.AppendLine();
			_ = output.AppendLine("```hotpotato");
			_ = output.AppendLine(DeclarationText.Declaration(module.Source, symbol.Declaration));
			_ = output.AppendLine("```");
			_ = output.AppendLine();
			foreach (var member in symbols.Where(item => item.Module == module && item.Owner == symbol.Declaration))
			{
				_ = output.AppendLine($"<a id=\"{member.Anchor}\"></a>");
				_ = output.AppendLine();
				var documentation = DocumentationComment.Read(module.Source, member.Declaration);
				if (documentation.Length == 0)
					continue;

				_ = output.AppendLine($"#### {member.Name}");
				_ = output.AppendLine();
				_ = output.AppendLine(Render(documentation, member, symbols));
				_ = output.AppendLine();
			}
		}
	}

	private static string Render(string comment, Symbol symbol, IReadOnlyList<Symbol> symbols) =>
		new DocumentationMarkdown(comment).Render(reference =>
		{
			if (Parameters(symbol.Declaration).Contains(reference, StringComparer.Ordinal) ||
			    symbol.Owner is { } owner && Parameters(owner).Contains(reference, StringComparer.Ordinal))
				return $"`{reference}`";

			var target = Resolve(reference, symbol, symbols);
			if (target is null)
				return null;

			var visible = target.Owner is null
				? DeclarationText.IsPublic(target.Declaration)
				: DeclarationText.IsPublic(target.Owner);

			return visible ? $"[`{reference}`](#{target.Anchor})" : $"`{reference}`";
		});

	private static IEnumerable<string> Parameters(AstNode declaration) => declaration.Children
		.Where(node => node.Kind is AstKind.ParameterList or AstKind.GenericParameters or AstKind.NamedParameters)
		.SelectMany(ParametersIn);

	private static IEnumerable<string> ParametersIn(AstNode node) =>
		node.Kind is AstKind.Parameter or AstKind.GenericParameter
			? [node.Value!]
			: node.Children.SelectMany(ParametersIn);

	private static Symbol? Resolve(string reference, Symbol context, IReadOnlyList<Symbol> symbols)
	{
		var available = symbols.Where(symbol => symbol.Module.Target is null ||
			symbol.Module.Target == context.Module.Target).ToArray();
		var owner = context.Owner ?? context.Declaration;
		var ownMember = available.Where(symbol => symbol.Module == context.Module &&
			symbol.Owner == owner && symbol.Name == reference).ToArray();
		if (ownMember.Length > 0)
			return ownMember.Length == 1 ? ownMember[0] : null;

		// Qualified names are explicit. Otherwise the compiler searches the current source, namespace, then imports.
		var top = available.Where(symbol => symbol.Owner is null &&
			(symbol.Module == context.Module || symbol.Declaration.Children.Any(child =>
				child is { Kind: AstKind.Visibility, Value: "public" or "internal", }))).ToArray();
		var exact = reference.Contains('.')
			? top.Where(symbol => symbol.QualifiedName == reference).ToArray()
			: [];
		if (exact.Length > 0)
			return exact.Length == 1 ? exact[0] : null;

		if (reference.Contains('.'))
		{
			var relative = top.Where(symbol => symbol.QualifiedName == context.Module.Namespace + "." + reference)
				.ToArray();
			if (relative.Length > 0)
				return relative.Length == 1 ? relative[0] : null;

			var importedQualified = top.Where(symbol => context.Module.Imports.Any(import =>
				symbol.QualifiedName == import + "." + reference)).ToArray();
			if (importedQualified.Length > 0)
				return importedQualified.Length == 1 ? importedQualified[0] : null;
		}
		if (reference.LastIndexOf('.') is var dot and >= 0)
		{
			var type = Resolve(reference[..dot], context, symbols);
			var members = available.Where(symbol => type is not null && symbol.Owner == type.Declaration &&
				symbol.Module == type.Module && symbol.Name == reference[(dot + 1)..] &&
				(symbol.Declaration.Kind == AstKind.Case || DeclarationText.IsPublic(symbol.Declaration))).ToArray();

			return members.Length == 1 ? members[0] : null;
		}

		var matching = top.Where(symbol => symbol.Name == reference).ToArray();
		var local = matching.Where(symbol => symbol.Module == context.Module).ToArray();
		if (local.Length > 0)
			return local.Length == 1 ? local[0] : null;

		var sameNamespace = matching.Where(symbol => symbol.Module.Namespace == context.Module.Namespace).ToArray();
		if (sameNamespace.Length > 0)
			return sameNamespace.Length == 1 ? sameNamespace[0] : null;

		var imported = matching.Where(symbol => context.Module.Imports.Contains(symbol.Module.Namespace,
			StringComparer.Ordinal)).ToArray();

		return imported.Length == 1 ? imported[0] : null;
	}
}
