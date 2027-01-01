namespace HotPotato.Compiler;

public static class DocumentationFiles
{
	public const string ProjectPath = "docs/project.md";

	public static string? NamespacePath(string name)
	{
		if (!name.Split('.').All(segment => segment.Length > 0 &&
			(char.IsAsciiLetter(segment[0]) || segment[0] == '_') &&
			segment.All(character => char.IsAsciiLetterOrDigit(character) || character == '_')))
			return null;

		return $"docs/namespaces/{name}.md";
	}

	public static string? ReadProject(string root) => Read(root, ProjectPath);

	public static string? ReadNamespace(string root, string name) =>
		NamespacePath(name) is { } path ? Read(root, path) : null;

	private static string? Read(string root, string relative)
	{
		var path = Path.Combine(root, relative);
		return File.Exists(path) ? File.ReadAllText(path).Trim() : null;
	}
}
