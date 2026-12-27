using System.Buffers.Binary;
using System.Text;

namespace HotPotato.Tooling;

public sealed record RuntimeCapabilities(string ProductVersion, IReadOnlyList<ushort> BytecodeVersions, int MaxImageBytes, IReadOnlyList<byte> PatchVersions)
{
	public static RuntimeCapabilities Decode(byte[] payload)
	{
		try
		{
			var encoding = new UTF8Encoding(false, true);
			using var reader = new BinaryReader(new MemoryStream(payload), encoding);
			string? product = null;
			List<ushort> versions = [];
			byte[] patches = [];
			var maximum = 0u;
			HashSet<byte> seen = [];

			while (reader.BaseStream.Position < reader.BaseStream.Length)
			{
				var id = reader.ReadByte();
				var length = reader.ReadUInt16();
				var value = reader.ReadBytes(length);
				if (value.Length != length || (id is >= 1 and <= 4 && !seen.Add(id)))
					throw InvalidCapabilities();

				switch (id)
				{
					case 1:
						product = encoding.GetString(value);
						break;
					case 2:
						if (length == 0 || length % sizeof(ushort) != 0)
							throw InvalidCapabilities();

						for (var offset = 0; offset < length; offset += sizeof(ushort))
							versions.Add(BinaryPrimitives.ReadUInt16LittleEndian(value.AsSpan(offset)));

						break;
					case 3:
						patches = value;
						break;
					case 4:
						if (length != sizeof(uint))
							throw InvalidCapabilities();

						maximum = BinaryPrimitives.ReadUInt32LittleEndian(value);
						break;
				}
			}

			if (string.IsNullOrWhiteSpace(product) || versions.Count == 0 || versions.Contains((ushort)0) ||
				patches.Contains((byte)0) || maximum == 0 || maximum > int.MaxValue)
				throw InvalidCapabilities();

			return new(product, versions, (int)maximum, patches);
		}
		catch (Exception exception) when (exception is EndOfStreamException or DecoderFallbackException)
		{
			throw new IOException("The runtime returned invalid capabilities.", exception);
		}
	}

	private static IOException InvalidCapabilities() => new("The runtime returned invalid capabilities.");

	public void ValidateImage(ReadOnlySpan<byte> image)
	{
		if (image.Length < 6 || !image[..4].SequenceEqual("HPBC"u8))
			throw new IOException("Invalid bytecode image signature.");

		var version = BinaryPrimitives.ReadUInt16LittleEndian(image[4..]);
		if (!BytecodeVersions.Contains(version))
			throw new IOException($"Bytecode format {version} is incompatible with runtime {ProductVersion} (supports {string.Join(", ", BytecodeVersions)}).");

		if (image.Length > MaxImageBytes)
			throw new IOException($"The runtime supports images up to {MaxImageBytes} bytes.");
	}
}
