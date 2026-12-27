using System.Buffers.Binary;
using System.Text;

namespace HotPotato.Cli.Deployment;

internal static class ProtocolTrace
{
	public static void Request(byte command, byte[] payload)
	{
		var name = command switch { 1 => "Upload", 2 => "Invoke", 3 => "Ping", _ => $"Unknown ({command})", };
		var details = command switch
		{
			1 when payload.Length >= 6 => $"Bytecode {BinaryPrimitives.ReadUInt16LittleEndian(payload.AsSpan(4))}",
			2 => Invocation(payload),
			_ => "",
		};

		CliFeedback.Trace("→", Message(name, details), "aqua");
	}

	public static void Response(byte status, string message, long elapsed)
	{
		var name = status switch { 128 => "Success", 255 => "Error", _ => "Unknown", };

		CliFeedback.Trace("←", Message(name, message), status == 128 ? "green" : "red", elapsed);
	}

	private static string Message(string name, string details) => details.Length == 0 ? name : $"{name}: {details}";

	private static string Invocation(byte[] payload)
	{
		var fields = Encoding.UTF8.GetString(payload).Split('\0');

		return $"{fields[0]}({string.Join(", ", fields.Skip(1))})";
	}
}
