namespace HotPotato.Projects;

internal sealed class DependencySpec
{
	public string? Path { get; set; }

	public string? Git { get; set; }

	public string? Branch { get; set; }

	public string? Tag { get; set; }

	public string? Rev { get; set; }

	public string? Subdir { get; set; }

	public string Reference => Branch is not null ? $"refs/heads/{Branch}" :
		Tag is not null ? $"refs/tags/{Tag}" : Rev ?? "HEAD";
}
