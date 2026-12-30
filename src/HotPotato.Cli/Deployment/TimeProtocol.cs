using System.Text;

namespace HotPotato.Cli.Deployment;

internal static class TimeProtocol
{
	public const byte Configure = 10;
	public const byte Status = 11;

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
