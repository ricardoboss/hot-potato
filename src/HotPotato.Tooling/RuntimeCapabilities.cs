using System.Buffers.Binary;
using System.Globalization;

namespace HotPotato.Tooling;

public sealed record RuntimeCapabilities(string ProductVersion, IReadOnlyList<ushort> BytecodeVersions, int MaxImageBytes)
{
	public static RuntimeCapabilities Parse(string response)
	{
		var fields = response.Split("; ", StringSplitOptions.None);
		if (fields.Length != 4 || fields[0] != "Hot Potato" || !fields[1].StartsWith("runtime ", StringComparison.Ordinal) ||
			!fields[2].StartsWith("bytecode ", StringComparison.Ordinal) || !fields[3].StartsWith("max image ", StringComparison.Ordinal) ||
			!fields[3].EndsWith(" bytes", StringComparison.Ordinal))
			throw new IOException("The runtime does not advertise bytecode compatibility. Install the matching resident runtime before uploading.");

		var version = fields[1]["runtime ".Length..];
		var accepted = fields[2]["bytecode ".Length..].Split(',');
		List<ushort> versions = [];
		foreach (var item in accepted)
		{
			if (!ushort.TryParse(item, NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number == 0)
				throw new IOException("The runtime returned an invalid bytecode version.");

			versions.Add(number);
		}

		if (version.Length == 0 || !int.TryParse(fields[3]["max image ".Length..^" bytes".Length], NumberStyles.None, CultureInfo.InvariantCulture, out var max) || max <= 0)
			throw new IOException("The runtime returned invalid capabilities.");

		return new(version, versions, max);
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
