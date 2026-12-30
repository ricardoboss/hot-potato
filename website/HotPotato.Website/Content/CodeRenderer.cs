using System.Text.Encodings.Web;
using HotPotato.Bytecode;
using HotPotato.Compiler;
using HotPotato.Syntax;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Syntax;

namespace HotPotato.Website.Content;

internal sealed class CodeRenderer(bool showControlsByDefault, IReadOnlyDictionary<string, string> snippets)
	: CodeBlockRenderer
{
	public List<RunnableSample> Samples { get; } = [];

	protected override void Write(HtmlRenderer renderer, CodeBlock obj)
	{
		if (obj is FencedCodeBlock { Info: "diff" } diff)
		{
			var lines = diff.Lines.ToString().Split('\n');

			if (diff.Arguments?.Trim() is { Length: > 0 } expected)
			{
				var before = string.Join('\n',
					lines.Where(line => line.StartsWith(' ') || line.StartsWith('-')).Select(line => line[1..]));
				var after = string.Join('\n',
					lines.Where(line => line.StartsWith(' ') || line.StartsWith('+')).Select(line => line[1..]));
				var compilation = new CompilerService().Compile(before);

				if (!compilation.Diagnostics.Any(diagnostic => diagnostic.Code == expected))
					throw new InvalidOperationException(
						$"Patch must start with {expected}: " +
						$"{string.Join("; ", compilation.Diagnostics.Select(item => item.Message))}");

				var diagnostics = expected.StartsWith("HP1", StringComparison.Ordinal)
					? new HotPotatoParserService().Parse(after).Diagnostics
					: new CompilerService().Compile(after).Diagnostics;

				if (diagnostics.Count != 0)
					throw new InvalidOperationException(
						$"Patch must fix {expected}: {string.Join("; ", diagnostics.Select(item => item.Message))}");
			}

			_ = renderer.Write("<pre class=\"diff\"><code>");

			foreach (var line in lines)
			{
				var kind = line.StartsWith('+') ? "addition" : line.StartsWith('-') ? "deletion" : "context";
				_ = renderer.Write($"<span class=\"{kind}\">{HtmlEncoder.Default.Encode(line)}</span>\n");
			}

			_ = renderer.Write("</code></pre>\n");

			return;
		}

		if (obj is not FencedCodeBlock block || block.Info is not ("hotpotato" or "hotpotato-run" or "hotpotato-error" or "hotpotato-device"))
		{
			base.Write(renderer, obj);

			return;
		}

		var source = block.Lines.ToString();
		var highlighted = snippets[source];

		if (block.Info == "hotpotato-device")
		{
			var target = block.Arguments?.Trim();
			var compilation = new CompilerService(target).Compile(source);
			if (compilation.Program is not { } program)
				throw new InvalidOperationException(
					$"Device tutorial does not compile for {target}: " +
					$"{string.Join("; ", compilation.Diagnostics.Select(item => item.Message))}");

			_ = BytecodeEmitter.Emit(program);
		}

		if (block.Info == "hotpotato-error")
		{
			var code = block.Arguments?.Trim();
			var compilation = new CompilerService().Compile(source);

			if (!compilation.Diagnostics.Any(diagnostic => diagnostic.Code == code))
				throw new InvalidOperationException(
					$"Diagnostic example must produce {code}: " +
					$"{string.Join("; ", compilation.Diagnostics.Select(item => item.Code + ": " + item.Message))}");
		}

		if (block.Info == "hotpotato-run")
		{
			var spec = (block.Arguments ?? "").Split('|', 2, StringSplitOptions.TrimEntries);

			if (spec.Length != 2)
				throw new InvalidOperationException("Runnable example must have an expected output after |.");

			var parts = spec[0].Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

			if (parts.Length == 0)
				throw new InvalidOperationException("Runnable code block must specify a function.");

			var compilation = new CompilerService().Compile(source);

			if (compilation.Program is null ||
			    !compilation.Program.Functions.Any(function => function.Name == parts[0]))
				throw new InvalidOperationException(
					$"Runnable example {parts[0]} does not compile: " +
					$"{string.Join("; ", compilation.Diagnostics.Select(item => item.Message))}");

			Samples.Add(new(BytecodeEmitter.Emit(compilation.Program).Bytes,
				parts[0],
				parts.Length == 2 ? parts[1] : "",
				spec[1]));
			Func<string, string> encode = HtmlEncoder.Default.Encode;
			_ = renderer.Write(
				"<div class=\"playground-placeholder\" data-playground " +
				$"data-expanded=\"{showControlsByDefault.ToString().ToLowerInvariant()}\" " +
				$"data-source=\"{encode(source)}\" " +
				$"data-function=\"{encode(parts[0])}\" " +
				$"data-arguments=\"{encode(parts.Length == 2 ? parts[1] : "")}\">{highlighted}" +
				"<button class=\"button primary run-snippet\" " +
				"disabled title=\"Loading playground\">Run</button></div>\n");

			return;
		}

		_ = renderer.Write($"<div class=\"hotpotato-code\">{highlighted}</div>\n");
	}
}
