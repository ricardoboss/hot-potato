using HotPotato.Tooling;

namespace HotPotato.Cli.Deployment;

internal static class PersistentProtocol
{
	public const byte Install = 13;
	public const byte Status = 14;
	public const byte Busy = 136;

	public static void RequireInstallation(RuntimeCapabilities capabilities)
	{
		if (!capabilities.OptionalCommands.Contains(Install))
			throw new IOException("The runtime does not support persistent installation. Update the device runtime first.");
	}
}
