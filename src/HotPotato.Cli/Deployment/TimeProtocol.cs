using System.Buffers.Binary;
using System.Text;

namespace HotPotato.Cli.Deployment;

internal static class TimeProtocol
{
	public const byte Configure = 10;
	public const byte Status = 11;
	public const byte Offset = 12;

	public static byte[] EncodeOffset(string offset)
	{
		if (offset.Length != 6 || offset[0] is not ('+' or '-') || offset[3] != ':' ||
		    !char.IsAsciiDigit(offset[1]) || !char.IsAsciiDigit(offset[2]) ||
		    !char.IsAsciiDigit(offset[4]) || !char.IsAsciiDigit(offset[5]))
			throw new ArgumentException("Enter a UTC offset such as +01:00 or -05:30.");

		var hours = (offset[1] - '0') * 10 + offset[2] - '0';
		var minutes = (offset[4] - '0') * 10 + offset[5] - '0';
		if (hours > 23 || minutes > 59)
			throw new ArgumentException("UTC offset must be between -23:59 and +23:59.");

		var total = (hours * 60 + minutes) * (offset[0] == '-' ? -1 : 1);
		var payload = new byte[2];
		BinaryPrimitives.WriteInt16LittleEndian(payload, (short)total);

		return payload;
	}

	public static byte[] Encode(string server)
	{
		if (server.Length is < 1 or > 253 ||
		    server.Split('.').Any(label => label.Length is < 1 or > 63 ||
		        label[0] == '-' || label[^1] == '-' ||
		        label.Any(character => !char.IsAsciiLetterOrDigit(character) && character != '-')))
			throw new ArgumentException("Enter an NTP server hostname or IPv4 address.");

		return Encoding.ASCII.GetBytes(server);
	}
}
