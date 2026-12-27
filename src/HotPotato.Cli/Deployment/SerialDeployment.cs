using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Ports;
using System.Text;
using HotPotato.Tooling;

namespace HotPotato.Cli.Deployment;

internal sealed class SerialDeployment : IDisposable
{
	private const int MaxPayload = 32 * 1024;
	private static readonly byte[] Magic = "HPD1"u8.ToArray();
	private readonly SerialPort port;
	private RuntimeCapabilities? capabilities;
	private byte[]? previousImage;

	public SerialDeployment(string name)
	{
		port = new(name, 115200)
		{
			ReadTimeout = 5000,
			WriteTimeout = 5000,
			DtrEnable = false,
			RtsEnable = false,
		};
		port.Open();
	}

	public string Upload(byte[] image, bool full = false, Action<string, string, string, long?>? trace = null)
	{
		capabilities ??= RuntimeCapabilities.Decode(RequestBytes(3, [], trace));
		capabilities.ValidateImage(image);

		try
		{
			if (!full && previousImage is { } previous)
			{
				if (previous.AsSpan().SequenceEqual(image))
					return "Unchanged";

				if (capabilities.PatchVersions.Contains(ImageDelta.Version))
				{
					var patch = ImageDelta.Create(previous, image);
					if (patch.Length < image.Length)
					{
						try
						{
							var result = Request(4, patch, trace);
							previousImage = image;

							return result;
						}
						catch (PatchBaseMismatchException)
						{
							previousImage = null;
						}
					}
				}
			}

			var confirmation = Request(1, image, trace);
			previousImage = image;

			return confirmation;
		}
		catch
		{
			previousImage = null;
			throw;
		}
	}

	public string Request(byte command, byte[] payload, Action<string, string, string, long?>? trace = null) =>
		Encoding.UTF8.GetString(RequestBytes(command, payload, trace));

	private byte[] RequestBytes(byte command, byte[] payload, Action<string, string, string, long?>? trace)
	{
		if (payload.Length > MaxPayload)
		{
			throw new IOException($"Payload exceeds {MaxPayload} bytes.");
		}

		var header = new byte[13];
		Magic.CopyTo(header, 0);
		header[4] = command;
		BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(5), (uint)payload.Length);
		var checksum = Checksum(payload);
		BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(9), checksum);
		if (trace is not null)
			ProtocolTrace.Request(command, payload, trace);

		var stopwatch = Stopwatch.StartNew();
		port.Write(header, 0, header.Length);
		port.Write(payload, 0, payload.Length);

		// Ignore ESP-IDF console output before the framed response.
		var matched = 0;
		while (matched < Magic.Length)
		{
			var value = port.ReadByte();
			matched = value == Magic[matched] ? matched + 1 : value == Magic[0] ? 1 : 0;
		}

		ReadExactly(header.AsSpan(4));
		var length = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(5));
		if (length > MaxPayload)
		{
			throw new IOException("Invalid response length.");
		}

		var response = new byte[length];
		ReadExactly(response);
		if (Checksum(response) != BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(9)))
		{
			throw new IOException("Invalid response checksum.");
		}

		if (trace is not null)
			ProtocolTrace.Response(command, header[4], response, stopwatch.ElapsedMilliseconds, trace);


		return header[4] switch
		{
			128 => response,
			129 => throw new PatchBaseMismatchException(Encoding.UTF8.GetString(response)),
			255 => throw new IOException(Encoding.UTF8.GetString(response)),
			_ => throw new IOException("Invalid response status."),
		};
	}

	private void ReadExactly(Span<byte> buffer)
	{
		for (var i = 0; i < buffer.Length; i++)
		{
			buffer[i] = (byte)port.ReadByte();
		}
	}

	private static uint Checksum(ReadOnlySpan<byte> payload)
	{
		var crc = uint.MaxValue;
		foreach (var value in payload)
		{
			crc ^= value;

			for (var bit = 0; bit < 8; bit++)
			{
				crc = (crc >> 1) ^ (0xedb88320u & unchecked(0u - (crc & 1)));
			}
		}

		return ~crc;
	}

	public void Dispose() => port.Dispose();
}
