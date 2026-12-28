using HotPotato.Compiler;

namespace HotPotato.Projects;

public sealed record ProjectGraph(ProjectManifest Root, IReadOnlyList<ResolvedProject> Projects)
{
	public IReadOnlyList<ProjectSource> ReadSources() =>
		Projects.SelectMany(project => project.Manifest.ReadSources(project.Dependencies)).ToArray();
}
