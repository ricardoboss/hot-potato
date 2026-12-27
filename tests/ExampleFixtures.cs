using NUnit.Framework;

namespace HotPotato.Tests;

internal static class ExampleFixtures
{
    internal static IEnumerable<TestCaseData> Cases(string testName)
    {
        var root = Path.Combine(TestContext.CurrentContext.TestDirectory, "Examples");
        var paths = File.ReadAllLines(Path.Combine(root, "manifest.txt")).Order(StringComparer.Ordinal);
        foreach (var relativePath in paths)
        {
            var fullPath = Path.Combine(root, relativePath);
            yield return new TestCaseData(fullPath)
                .SetName($"{testName}({relativePath.Replace(Path.DirectorySeparatorChar, '/')})");
        }
    }
}
