using NUnit.Framework;

namespace HotPotato.Cli.Tests;

public sealed class DeviceDiscoveryTests
{
	[Test]
	public void SelectsTheOnlyRecognizedDeviceWithoutPrompting()
	{
		DeviceCandidate[] devices = [new("COM3", 1, 2, "ESP", true), new("COM5", 3, 4, "Unknown", false)];

		Assert.That(DeviceDiscovery.SelectPort(devices, null), Is.EqualTo("COM3"));
	}

	[Test]
	public void MultipleRecognizedDevicesRequireASelection()
	{
		DeviceCandidate[] devices =
		[
			new("COM3", 1, 2, "ESP", true), new("COM4", 1, 2, "ESP", true), new("COM5", 3, 4, "Unknown", false)
		];

		Assert.That(DeviceDiscovery.SelectPort(devices,
				candidates =>
				{
					Assert.That(candidates.Select(candidate => candidate.Port),
						Is.EqualTo(new[]
						{
							"COM3", "COM4",
						}));

					return candidates[1];
				}),
			Is.EqualTo("COM4"));
		Assert.That(() => DeviceDiscovery.SelectPort(devices, null),
			Throws.TypeOf<IOException>().With.Message.Contains("--port"));
	}

	[Test]
	public void UnknownAdaptersAreNotSelectedAutomatically()
	{
		DeviceCandidate[] devices = [new("COM5", 3, 4, "Unknown", false)];

		Assert.That(() => DeviceDiscovery.SelectPort(devices, null),
			Throws.TypeOf<IOException>().With.Message.Contains("device list"));
		Assert.That(DeviceDiscovery.SelectPort("COM5"), Is.EqualTo("COM5"));
	}
}
