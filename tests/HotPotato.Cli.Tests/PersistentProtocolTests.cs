using HotPotato.Cli.Deployment;
using HotPotato.Tooling;
using NUnit.Framework;

namespace HotPotato.Cli.Tests;

public sealed class PersistentProtocolTests
{
	[Test]
	public void RejectsInstallationWithoutAdvertisedSupport()
	{
		var capabilities = new RuntimeCapabilities("test", [1], 32768, [1]);
		Assert.That(() => PersistentProtocol.RequireInstallation(capabilities), Throws.TypeOf<IOException>());
		Assert.That(() => PersistentProtocol.RequireInstallation(capabilities with
		{
			OptionalCommands = [PersistentProtocol.Install, PersistentProtocol.Status],
		}), Throws.Nothing);
	}

	[TestCase("install")]
	[TestCase("install . --configuration Debug")]
	[TestCase("device app status")]
	public void ParsesProjectInstallationAndStatus(string command)
	{
		var result = CliApplication.Create().Parse(command.Split(' '));
		Assert.That(result.Errors, Is.Empty);
	}

	[Test]
	public void ReportsInstallationFingerprintAndBusyResponse()
	{
		var messages = new List<string>();
		ProtocolTrace.Request(PersistentProtocol.Install, [72, 80, 66, 67, 1, 0], (_, message, _, _) => messages.Add(message));
		ProtocolTrace.Response(PersistentProtocol.Install, 130, new byte[32], 1, (_, message, _, _) => messages.Add(message));
		ProtocolTrace.Response(PersistentProtocol.Install, PersistentProtocol.Busy, [.. "wait"u8], 1, (_, message, _, _) => messages.Add(message));
		Assert.That(messages, Is.EqualTo(new[] { "Install: 6 bytes (bytecode v1)", "ApplicationChanged: 000000000000", "Waiting for native work: wait", }));
	}
}
