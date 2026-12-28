namespace HotPotato.Projects;

public sealed record ResolvedProject(ProjectManifest Manifest, IReadOnlySet<string> Dependencies, bool Cached);
