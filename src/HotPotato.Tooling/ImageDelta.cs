using System.Buffers.Binary;
using System.Security.Cryptography;

namespace HotPotato.Tooling;

public static class ImageDelta
{
	public const byte Version = 1;
	public const int HeaderSize = 67;
	private const int MatchSize = 8;

	public static byte[] Create(ReadOnlySpan<byte> previous, ReadOnlySpan<byte> current)
	{
		if (previous.Length > ushort.MaxValue || current.Length > ushort.MaxValue)
			throw new ArgumentException("Image exceeds patch size limit.");

		using var stream = new MemoryStream();
		using var writer = new BinaryWriter(stream);
		writer.Write(Version);
		writer.Write(SHA256.HashData(previous));
		writer.Write(SHA256.HashData(current));
		writer.Write((ushort)current.Length);

		var offsets = new Dictionary<ulong, int>();
		for (var offset = 0; offset + MatchSize <= previous.Length; offset++)
			_ = offsets.TryAdd(BinaryPrimitives.ReadUInt64LittleEndian(previous[offset..]), offset);

		var position = 0;
		var literalStart = 0;

		while (position + MatchSize <= current.Length)
		{
			var key = BinaryPrimitives.ReadUInt64LittleEndian(current[position..]);

			if (!offsets.TryGetValue(key, out var offset))
			{
				position++;

				continue;
			}

			var length = Match(previous, current, offset, position);

			if (position + MatchSize <= previous.Length &&
			    BinaryPrimitives.ReadUInt64LittleEndian(previous[position..]) == key)
			{
				var alignedLength = Match(previous, current, position, position);

				if (alignedLength > length)
				{
					offset = position;
					length = alignedLength;
				}
			}

			WriteLiteral(writer, current[literalStart..position]);
			writer.Write((byte)0);
			writer.Write((ushort)offset);
			writer.Write((ushort)length);
			position += length;
			literalStart = position;
		}

		WriteLiteral(writer, current[literalStart..]);

		return stream.ToArray();
	}

	private static int Match(ReadOnlySpan<byte> previous, ReadOnlySpan<byte> current, int offset, int position)
	{
		var length = MatchSize;
		var maximum = Math.Min(previous.Length - offset, current.Length - position);
		while (length < maximum && previous[offset + length] == current[position + length])
			length++;

		return length;
	}

	private static void WriteLiteral(BinaryWriter writer, ReadOnlySpan<byte> bytes)
	{
		if (bytes.IsEmpty)
			return;

		writer.Write((byte)1);
		writer.Write((ushort)bytes.Length);
		writer.Write(bytes);
	}
}
