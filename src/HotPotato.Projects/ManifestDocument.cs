namespace HotPotato.Projects;

internal sealed class ManifestDocument
{
	public ProjectSettings? Project { get; set; }

	public SourceSettings? Sources { get; set; }

	public Dictionary<string, long> Limits { get; set; } = new(StringComparer.Ordinal);

	public Dictionary<string, DependencySpec> Dependencies { get; set; } = new(StringComparer.Ordinal);
}
