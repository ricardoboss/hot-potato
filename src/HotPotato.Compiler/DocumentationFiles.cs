namespace HotPotato.Compiler;

public static class DocumentationFiles
{
	public const string ProjectPath = "README.md";

	public static string? SdkNamespacePath(string name) =>
		IsNamespace(name) ? $"{name}.md" : null;

	public static string? ReadProject(string root) => Read(root, ProjectPath);

	public static string? ReadSdkNamespace(string root, string name) =>
		SdkNamespacePath(name) is { } path ? Read(root, path) : null;

	public static string? ReadNamespace(string sourceRoot, string projectNamespace, string name)
	{
		if (!IsNamespace(name))
			return null;

		if (name == projectNamespace)
			return Read(sourceRoot, ProjectPath);

		if (!name.StartsWith(projectNamespace + ".", StringComparison.Ordinal))
			return null;

		var directory = name[(projectNamespace.Length + 1)..].Replace('.', '/');

		return Read(sourceRoot, $"{directory}/{ProjectPath}");
	}

	private static bool IsNamespace(string name) =>
		name.Split('.').All(segment => segment.Length > 0 &&
			(char.IsAsciiLetter(segment[0]) || segment[0] == '_') &&
			segment.All(character => char.IsAsciiLetterOrDigit(character) || character == '_'));

	private static string? Read(string root, string relative)
	{
		var path = Path.Combine(root, relative);

		return File.Exists(path) ? File.ReadAllText(path).Trim() : null;
	}
}
