using System.Text;
using System.Text.Encodings.Web;
using HotPotato.Bytecode;
using HotPotato.Compiler;
using HotPotato.Grammar;
using HotPotato.Syntax;
using HotPotato.Tooling;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Syntax;

namespace HotPotato.Website.Content;

internal sealed class CodeRenderer : CodeBlockRenderer
{
	public List<RunnableSample> Samples { get; } = [];

	protected override void Write(HtmlRenderer renderer, CodeBlock obj)
	{
		if (obj is not FencedCodeBlock block || block.Info is not ("hotpotato" or "hotpotato-run" or "csharp"))
		{
			base.Write(renderer, obj);

			return;
		}

		var source = block.Lines.ToString();
		var highlighted = Highlight(source);

		if (block.Info == "hotpotato-run")
		{
			var spec = (block.Arguments ?? "").Split('|', 2, StringSplitOptions.TrimEntries);
			if (spec.Length != 2)
				throw new InvalidOperationException("Runnable example must have an expected output after |.");

			var parts = spec[0].Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
			if (parts.Length == 0)
				throw new InvalidOperationException("Runnable code block must specify a function.");

			var compilation = new CompilerService().Compile(source);
			if (compilation.Program is null || !compilation.Program.Functions.Any(function => function.Name == parts[0]))
				throw new InvalidOperationException($"Runnable example {parts[0]} does not compile: {string.Join("; ", compilation.Diagnostics.Select(item => item.Message))}");

			Samples.Add(new(BytecodeEmitter.Emit(compilation.Program).Bytes, parts[0], parts.Length == 2 ? parts[1] : "", spec[1]));
			Func<string, string> encode = HtmlEncoder.Default.Encode;
			_ = renderer.Write($"<div class=\"playground-placeholder\" data-playground data-source=\"{encode(source)}\" data-function=\"{encode(parts[0])}\" data-arguments=\"{encode(parts.Length == 2 ? parts[1] : "")}\"><pre><code>{highlighted}</code></pre><p>Loading interactive playground…</p></div>\n");

			return;
		}

		_ = renderer.Write($"<pre class=\"hotpotato-code\"><code>{highlighted}</code></pre>\n");
	}

	private static string Highlight(string source)
	{
		var builder = new StringBuilder();
		var offset = 0;
		Func<string, string> encode = HtmlEncoder.Default.Encode;
		foreach (var token in new HotPotatoParserService().Tokenize(source).Tokens.Where(token => token.Kind != SyntaxTokenKind.Eof))
		{
			if (token.Span.Start > offset)
				_ = builder.Append(encode(source[offset..token.Span.Start]));

			var text = encode(source.Substring(token.Span.Start, token.Span.Length));
			var kind = SyntaxHighlighting.Classify(token);
			_ = builder.Append(kind == SyntaxHighlightKind.Plain ? text : $"<span class=\"token-{kind.ToString().ToLowerInvariant()}\">{text}</span>");
			offset = token.Span.Start + token.Span.Length;
		}

		if (offset < source.Length)
			_ = builder.Append(encode(source[offset..]));

		return builder.ToString();
	}
}
