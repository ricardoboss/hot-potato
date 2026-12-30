using System.Text;
using System.Diagnostics;

namespace HotPotato.Cli.Deployment;

internal static class WifiProtocol
{
	public const byte Configure = 6;
	public const byte Status = 7;
	public const byte Forget = 8;

	public static string WaitForConnection(Func<string> getStatus, TimeSpan timeout, Action<TimeSpan> delay)
	{
		var elapsed = Stopwatch.StartNew();

		while (true)
		{
			var status = getStatus();

			if (status == "Wi-Fi connected")
				return status;

			if (status != "Wi-Fi connecting")
				throw new InvalidOperationException(status);

			var remaining = timeout - elapsed.Elapsed;

			if (remaining <= TimeSpan.Zero)
				throw new TimeoutException("Wi-Fi connection timed out. Credentials remain saved.");

			delay(remaining < TimeSpan.FromMilliseconds(250) ? remaining : TimeSpan.FromMilliseconds(250));
		}
	}

	public static byte[] Encode(string ssid, string password)
	{
		var ssidBytes = Encoding.UTF8.GetByteCount(ssid);

		if (ssidBytes is < 1 or > 32 || ssid.Any(char.IsControl))
			throw new ArgumentException("Wi-Fi SSID must contain 1–32 UTF-8 bytes and no control characters.");

		if (password.Length is < 8 or > 64 ||
		    password.Any(character => character is < ' ' or > '~') ||
		    password.Length == 64 && !password.All(Uri.IsHexDigit))
			throw new ArgumentException("Use an 8–63 character WPA2 passphrase or a 64-digit hexadecimal PSK.");

		var payload = new byte[3 + ssidBytes + password.Length];
		payload[0] = 1;
		payload[1] = (byte)ssidBytes;
		payload[2] = (byte)password.Length;
		_ = Encoding.UTF8.GetBytes(ssid, payload.AsSpan(3));
		_ = Encoding.ASCII.GetBytes(password, payload.AsSpan(3 + ssidBytes));

		return payload;
	}
}
