using Tomlyn;
using Tomlyn.Serialization;

namespace HotPotato.Cli.Toolchain;

internal sealed class UpdateSettings
{
	[TomlPropertyName("check-for-updates")]
	public bool Enabled { get; set; } = true;

	[TomlPropertyName("allow-prerelease-updates")]
	public bool AllowPrerelease { get; set; }

	public static UpdateSettings Read(string directory)
	{
		var path = Path.Combine(directory, "config.toml");
		return File.Exists(path)
			? TomlSerializer.Deserialize(File.ReadAllText(path), UpdateTomlContext.Default.UpdateSettings) ?? new()
			: new();
	}
}
