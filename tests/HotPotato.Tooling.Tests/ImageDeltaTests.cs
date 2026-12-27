using System.Security.Cryptography;
using NUnit.Framework;

namespace HotPotato.Tooling.Tests;

public sealed class ImageDeltaTests
{
	[TestCase(0)]
	[TestCase(3)]
	[TestCase(-3)]
	public void EncodesCopyAndInsertOperationsForGrowingAndShrinkingImages(int change)
	{
		var previous = Enumerable.Range(0, 256).Select(value => (byte)value).ToArray();
		var current = previous.ToList();
		current[60] = 123;
		if (change > 0)
			current.InsertRange(90, Enumerable.Repeat((byte)77, change));
		else if (change < 0)
			current.RemoveRange(90, -change);

		var target = current.ToArray();
		var delta = ImageDelta.Create(previous, target);
		Assert.That(delta, Has.Length.LessThan(target.Length));
		using var reader = new BinaryReader(new MemoryStream(delta));
		Assert.That(reader.ReadByte(), Is.EqualTo(ImageDelta.Version));
		Assert.That(reader.ReadBytes(32), Is.EqualTo(SHA256.HashData(previous)));
		Assert.That(reader.ReadBytes(32), Is.EqualTo(SHA256.HashData(target)));
		Assert.That(reader.ReadUInt16(), Is.EqualTo(target.Length));
		List<byte> reconstructed = [];
		while (reader.BaseStream.Position < reader.BaseStream.Length)
		{
			switch (reader.ReadByte())
			{
				case 0:
					var offset = reader.ReadUInt16();
					var length = reader.ReadUInt16();
					reconstructed.AddRange(previous.AsSpan(offset, length).ToArray());
					break;
				case 1:
					reconstructed.AddRange(reader.ReadBytes(reader.ReadUInt16()));
					break;
				default:
					Assert.Fail("Invalid patch operation.");
					break;
			}
		}

		Assert.That(reconstructed, Is.EqualTo(target));
	}
}
