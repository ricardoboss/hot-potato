using HotPotato.Cli.LanguageServer.Protocol;
using HotPotato.Compiler;
using HotPotato.Syntax;

namespace HotPotato.Cli.LanguageServer;

internal sealed partial class Server
{
	// Register deterministic diagnostic fixes here to get all three scopes.
	private static readonly DiagnosticFix[] diagnosticFixes =
	[
		new(EditorDiagnosticCodes.RedundantBorrow, "Remove redundant borrow", "Remove all redundant borrows",
			RemoveBorrowPrefix),
		new(EditorDiagnosticCodes.RedundantEffect, "Remove redundant effect annotation",
			"Remove all redundant effect annotations", RemoveEffectAnnotation),
	];

	private IEnumerable<LspCodeAction> DiagnosticFixActions(OpenDocument document, IReadOnlyList<SyntaxDiagnostic> diagnostics,
		int start, int end)
	{
		var relevant = diagnostics.Where(diagnostic => diagnostic.Span.Start <= end &&
		                                             diagnostic.Span.Start + diagnostic.Span.Length >= start).ToArray();
		var rules = diagnosticFixes.Where(rule => relevant.Any(diagnostic => diagnostic.Code == rule.Code)).ToArray();
		if (rules.Length == 0)
			yield break;

		var source = document.Source;
		var projectDiagnostics = workspace.ProjectFixDiagnostics(document);
		var all = projectDiagnostics ?? [.. diagnostics.Select(diagnostic => (source, diagnostic))];
		var directory = Path.GetDirectoryName(document.Path)!;
		foreach (var rule in rules)
		{
			foreach (var diagnostic in relevant.Where(diagnostic => diagnostic.Code == rule.Code)
			         .DistinctBy(diagnostic => diagnostic.Span))
			{
				var edits = rule.Edits(source, diagnostic.Span);
				if (edits.Length > 0)
					yield return new(rule.Title, "quickfix", new(new() { [document.Uri] = edits, }));
			}

			var fixes = all.Where(item => item.Diagnostic.Code == rule.Code)
				.DistinctBy(item => item.Diagnostic.Span)
				.Select(item => (Path: item.Source.Path!, Edits: rule.Edits(item.Source, item.Diagnostic.Span)))
				.Where(item => item.Edits.Length > 0).ToArray();
			var file = fixes.Where(item => PathsEqual(item.Path, document.Path)).ToArray();
			if (file.Length > 1 && FixAll(rule, "file", file) is { } fileAction)
				yield return fileAction;

			if (projectDiagnostics is null)
				continue;

			var folder = fixes.Where(item => IsUnderDirectory(item.Path, directory)).ToArray();
			if (folder.Length > file.Length && FixAll(rule, "directory", folder) is { } directoryAction)
				yield return directoryAction;

			if (fixes.Length > file.Length && FixAll(rule, "project", fixes) is { } projectAction)
				yield return projectAction;
		}
	}

	private static LspCodeAction? FixAll(DiagnosticFix rule, string scope, (string Path, LspTextEdit[] Edits)[] fixes)
	{
		var changes = new Dictionary<string, LspTextEdit[]>();
		foreach (var group in fixes.GroupBy(item => new Uri(item.Path).AbsoluteUri))
		{
			var edits = group.SelectMany(item => item.Edits).Distinct()
				.OrderBy(edit => edit.Range.Start.Line).ThenBy(edit => edit.Range.Start.Character).ToArray();
			for (var index = 1; index < edits.Length; index++)
			{
				var previous = edits[index - 1].Range;
				var next = edits[index].Range.Start;
				if (previous.Start == next || (previous.End.Line, previous.End.Character).CompareTo((next.Line, next.Character)) > 0)
					return null;
			}

			changes.Add(group.Key, edits);
		}

		return new($"{rule.FixAllTitle} in {scope}", "quickfix", new(changes));
	}

	private static LspTextEdit[] RemoveEffectAnnotation(SourceText source, SourceSpan span)
	{
		var text = source.Text.Substring(span.Start, span.Length);
		var tokens = new HotPotatoParserService().Tokenize(text).Tokens;
		// Only remove the compiler-selected attributes and separators, not comments.
		if (tokens.Any(token => token.IsTrivia && !string.IsNullOrWhiteSpace(token.Text)))
			return [.. tokens.Where(token => !token.IsTrivia && token.Span.Length > 0)
				.Select(token => new LspTextEdit(
					Range(source, source.Span(span.Start + token.Span.Start, token.Span.Length)), ""))];

		var start = span.Start;
		var end = start + span.Length;
		if (text.StartsWith('['))
		{
			while (end < source.Text.Length && source.Text[end] is ' ' or '\t')
				end++;

			var lineStart = start;
			while (lineStart > 0 && source.Text[lineStart - 1] is ' ' or '\t')
				lineStart--;

			if ((lineStart == 0 || source.Text[lineStart - 1] == '\n') &&
			    end < source.Text.Length && source.Text[end] is '\r' or '\n')
			{
				start = lineStart;
				if (source.Text[end] == '\r')
					end++;

				if (end < source.Text.Length && source.Text[end] == '\n')
					end++;
			}
		}

		return [new(Range(source, source.Span(start, end - start)), "")];
	}

	private static bool PathsEqual(string left, string right) => left.Equals(right,
		OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

	private static bool IsUnderDirectory(string path, string directory)
	{
		var relative = Path.GetRelativePath(directory, path);
		return !Path.IsPathRooted(relative) && relative != ".." &&
		       !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
	}
}
