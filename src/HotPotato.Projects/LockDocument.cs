namespace HotPotato.Projects;

internal sealed class LockDocument
{
	public LockedSdk? Sdk { get; set; }

	public List<LockedGitDependency> Git { get; set; } = [];
}
