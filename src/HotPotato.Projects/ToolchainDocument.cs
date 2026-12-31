using Tomlyn;

namespace HotPotato.Projects;

public sealed class ToolchainDocument
{
	public ToolchainSettings? Toolchain { get; set; }

	public static ToolchainSettings? Read(string path)
	{
		try
		{
			return TomlSerializer.Deserialize(File.ReadAllText(path), ProjectTomlContext.Default.ToolchainDocument)
				?.Toolchain;
		}
		catch (TomlException exception)
		{
			throw new ProjectException($"{path}: {exception.Message}");
		}
	}
}
