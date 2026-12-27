using System.Text;
using NUnit.Framework;

namespace HotPotato.Tooling.Tests;

public sealed class RuntimeCapabilitiesTests
{
	[Test]
	public void AcceptsCompatibleImageAndRejectsNewerFormat()
	{
		var capabilities = RuntimeCapabilities.Decode(Payload("0.1.0-alpha.1+deadbeef", [1], 1, 32768));

		Assert.DoesNotThrow(() => capabilities.ValidateImage([72, 80, 66, 67, 1, 0, 0, 0]));
		Assert.That(() => capabilities.ValidateImage([72, 80, 66, 67, 2, 0, 0, 0]), Throws.TypeOf<IOException>().With.Message.Contains("Bytecode format 2"));
	}

	[Test]
	public void AcceptsAdvertisedFormatsInsteadOfComparingProductVersions()
	{
		var capabilities = RuntimeCapabilities.Decode(Payload("0.3.0", [1, 2], 1, 16));

		Assert.That(capabilities.ProductVersion, Is.EqualTo("0.3.0"));
		Assert.That(capabilities.PatchVersion, Is.EqualTo(1));
		Assert.That(capabilities.MaxImageBytes, Is.EqualTo(16));
		Assert.DoesNotThrow(() => capabilities.ValidateImage([72, 80, 66, 67, 1, 0, 0, 0]));
		Assert.DoesNotThrow(() => capabilities.ValidateImage([72, 80, 66, 67, 2, 0, 0, 0]));
		Assert.That(() => capabilities.ValidateImage([72, 80, 66, 67, 9, 0, 0, 0]), Throws.TypeOf<IOException>());
	}

	[Test]
	public void RejectsUnstructuredOrIncompleteCapabilities()
	{
		Assert.That(() => RuntimeCapabilities.Decode("Hot Potato test; bytecode v1; patch v1; max image 32768 bytes"u8.ToArray()), Throws.TypeOf<IOException>());

		var valid = Payload("test", [1], 1, 32768);
		for (var length = 0; length < valid.Length; length++)
			Assert.That(() => RuntimeCapabilities.Decode(valid[..length]), Throws.TypeOf<IOException>());

		Assert.That(() => RuntimeCapabilities.Decode([..valid, 0]), Throws.TypeOf<IOException>());
		Assert.That(() => RuntimeCapabilities.Decode(Payload("test", [], 1, 32768)), Throws.TypeOf<IOException>());
		Assert.That(() => RuntimeCapabilities.Decode(Payload("test", [1], 0, 32768)), Throws.TypeOf<IOException>());
	}

	private static byte[] Payload(string product, ushort[] versions, byte patch, uint max)
	{
		var name = Encoding.UTF8.GetBytes(product);
		using var stream = new MemoryStream();
		using var writer = new BinaryWriter(stream);
		writer.Write((ushort)name.Length);
		writer.Write(name);
		writer.Write((byte)versions.Length);
		foreach (var version in versions)
			writer.Write(version);

		writer.Write(patch);
		writer.Write(max);

		return stream.ToArray();
	}
}
