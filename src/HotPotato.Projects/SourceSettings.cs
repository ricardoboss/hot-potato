namespace HotPotato.Projects;

internal sealed class SourceSettings
{
	public string Root { get; set; } = "src";

	public string[] Include { get; set; } = ["**/*.hp"];

	public string[] Exclude { get; set; } = [];
}
