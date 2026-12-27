using NUnit.Framework;

namespace HotPotato.Tooling.Tests;

public sealed class RuntimeCapabilitiesTests
{
	[TestCase("Hot Potato; runtime 0.1.0-alpha.1+deadbeef; bytecode 1; max image 32768 bytes")]
	public void AcceptsCompatibleImageAndRejectsNewerFormat(string response)
	{
		var capabilities = RuntimeCapabilities.Parse(response);

		Assert.DoesNotThrow(() => capabilities.ValidateImage([72, 80, 66, 67, 1, 0, 0, 0]));
		Assert.That(() => capabilities.ValidateImage([72, 80, 66, 67, 2, 0, 0, 0]), Throws.TypeOf<IOException>().With.Message.Contains("Bytecode format 2"));
	}

	[Test]
	public void AcceptsAdvertisedFormatsInsteadOfComparingProductVersions()
	{
		var capabilities = RuntimeCapabilities.Parse("Hot Potato; runtime 0.3.0; bytecode 1,2; max image 16 bytes");

		Assert.DoesNotThrow(() => capabilities.ValidateImage([72, 80, 66, 67, 1, 0, 0, 0]));
		Assert.DoesNotThrow(() => capabilities.ValidateImage([72, 80, 66, 67, 2, 0, 0, 0]));
		Assert.That(() => capabilities.ValidateImage([72, 80, 66, 67, 9, 0, 0, 0]), Throws.TypeOf<IOException>());
	}

	[TestCase("unknown")]
	[TestCase("Hot Potato; max image 32768 bytes")]
	public void RejectsUnknownCapabilityResponse(string response)
	{
		Assert.That(() => RuntimeCapabilities.Parse(response), Throws.TypeOf<IOException>());
	}
}
