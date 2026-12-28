namespace HotPotato.Projects;

internal sealed record LockedGitDependency(string Repository, string Reference, string Commit);
