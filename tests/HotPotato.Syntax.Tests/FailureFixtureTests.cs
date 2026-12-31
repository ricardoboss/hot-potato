using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using NUnit.Framework;

namespace HotPotato.Syntax.Tests;

public sealed class FailureFixtureTests
{
	private static IEnumerable<string> Failures() =>
		Directory.EnumerateFiles(Path.Combine(TestContext.CurrentContext.TestDirectory, "Failures"),
				"*.hp",
				SearchOption.AllDirectories)
			.OrderBy(path => path, StringComparer.Ordinal);

	[TestCaseSource(nameof(Failures))]
	public void ReportsExactExpectedDiagnostics(string path)
	{
		var expectedPath = path + ".diagnostics.json";
		Assert.That(File.Exists(expectedPath), Is.True, $"Missing expectation file: {expectedPath}");
		var expected = JsonSerializer.Deserialize<ExpectedDiagnostic[]>(File.ReadAllText(expectedPath));
		Assert.That(expected, Is.Not.Null.And.Not.Empty);

		var result = new HotPotatoParserService().Parse(File.ReadAllText(path), path);
		var actual = result.Diagnostics.Select(diagnostic => new ExpectedDiagnostic(
				diagnostic.Code,
				diagnostic.Message,
				diagnostic.Span.Line,
				diagnostic.Span.Column,
				diagnostic.Span.Length))
			.ToArray();

		Assert.That(result.Succeeded, Is.False);
		Assert.That(actual,
			Is.EqualTo(expected),
			"Diagnostic count, order, message, code, line, column and span length must match exactly.");
	}

	[SuppressMessage("ReSharper", "NotAccessedPositionalProperty.Local")]
	private sealed record ExpectedDiagnostic(string Code, string Message, int Line, int Column, int Length);
}
