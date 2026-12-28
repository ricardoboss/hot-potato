namespace HotPotato.Projects;

internal sealed class LockDocument
{
	public List<LockedGitDependency> Git { get; set; } = [];
}
