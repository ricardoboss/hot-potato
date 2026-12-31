using Tomlyn.Serialization;

namespace HotPotato.Projects;

public sealed class ToolchainSettings
{
	public string? Cli { get; set; }

	[TomlPropertyName("roll-forward")]
	public string? RollForward { get; set; }

	[TomlPropertyName("allow-prerelease")]
	public bool? AllowPrerelease { get; set; }
}
