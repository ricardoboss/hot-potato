using HotPotato.Compiler;

namespace HotPotato.Projects;

public sealed record ProjectGraph(ProjectManifest Root, IReadOnlyList<ResolvedProject> Projects)
{
	public IReadOnlyList<ProjectSource> ReadSources(IReadOnlyDictionary<string, string>? overlays = null) =>
	[
		.. Projects.SelectMany(project =>
			project.Manifest.ReadSources(project.Dependencies, project.Cached ? null : overlays))
	];
}
