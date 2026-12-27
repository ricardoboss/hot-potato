using System.Buffers.Binary;
using System.Text;

namespace HotPotato.Tooling;

public sealed record RuntimeCapabilities(string ProductVersion, IReadOnlyList<ushort> BytecodeVersions, int MaxImageBytes, byte PatchVersion)
{
	public static RuntimeCapabilities Decode(byte[] payload)
	{
		try
		{
			var encoding = new UTF8Encoding(false, true);
			using var reader = new BinaryReader(new MemoryStream(payload), encoding);
			var versionLength = reader.ReadUInt16();
			var version = encoding.GetString(reader.ReadBytes(versionLength));
			var count = reader.ReadByte();

			List<ushort> versions = [];
			for (var i = 0; i < count; i++)
				versions.Add(reader.ReadUInt16());

			var patch = reader.ReadByte();
			var max = reader.ReadUInt32();
			if (version.Length == 0 || count == 0 || versions.Contains((ushort)0) || patch == 0 || max == 0 ||
				max > int.MaxValue || reader.BaseStream.Position != reader.BaseStream.Length)
				throw new IOException("The runtime returned invalid capabilities.");

			return new(version, versions, (int)max, patch);
		}
		catch (Exception exception) when (exception is EndOfStreamException or DecoderFallbackException)
		{
			throw new IOException("The runtime returned invalid capabilities. Install the matching resident runtime before uploading.", exception);
		}
	}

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
