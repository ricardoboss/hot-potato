using HotPotato.Compiler;

namespace HotPotato.Projects;

public sealed record ProjectGraph(ProjectManifest Root, IReadOnlyList<ResolvedProject> Projects)
{
	public SdkSnapshot Sdk { get; init; } = SdkSnapshot.Bundled;

	public bool SdkLocked { get; init; }

	public string? SdkLockSource { get; init; }

	public string? ResolveTarget(string? requestedTarget = null)
	{
		var target = requestedTarget ?? Root.Target;

		if (target is not null && !Sdk.TargetIds.Contains(target, StringComparer.Ordinal))
			throw new ProjectException(
				$"Unknown target '{target}'. Supported targets: {string.Join(", ", Sdk.TargetIds)}.");

		foreach (var project in Projects)
		{
			if (project.Manifest == Root || project.Manifest.Target is not { } required || target == required)
				continue;

			throw new ProjectException(
				$"{project.Manifest.File}: target '{required}' is required; select it in [project].target or --target.");
		}

		return target;
	}

	public IReadOnlyList<ProjectSource> ReadSources(IReadOnlyDictionary<string, string>? overlays = null) =>
	[
		.. Projects.SelectMany(project =>
			project.Manifest.ReadSources(project.Dependencies, project.Cached ? null : overlays))
	];
}
