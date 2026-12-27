using System.Buffers.Binary;
using System.Text;

namespace HotPotato.Cli.Deployment;

internal static class ProtocolTrace
{
	public static void Request(byte command, byte[] payload, uint checksum)
	{
		var name = command switch { 1 => "Upload", 2 => "Invoke", 3 => "Ping", _ => $"Unknown ({command})", };
		var details = command switch
		{
			1 when payload.Length >= 6 => $"bytecode format={BinaryPrimitives.ReadUInt16LittleEndian(payload.AsSpan(4))}",
			2 => $"invocation={Encoding.UTF8.GetString(payload).Replace('\0', ' ')}",
			_ => "",
		};

		CliFeedback.Trace("→", $"HPD1 {name} ({command}) | payload {payload.Length} bytes | CRC32 {checksum:x8}{(details.Length > 0 ? $" | {details}" : "")}", "aqua");
	}

	public static void Response(byte status, int length, uint checksum, string message, long elapsed)
	{
		var name = status switch { 128 => "Success", 255 => "Error", _ => "Unknown", };

		CliFeedback.Trace("←", $"HPD1 {name} ({status}) | payload {length} bytes | CRC32 {checksum:x8} | {elapsed} ms | {message}", status == 128 ? "green" : "red");
	}
}
