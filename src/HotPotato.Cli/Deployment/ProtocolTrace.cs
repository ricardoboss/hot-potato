using System.Buffers.Binary;
using System.Text;
using HotPotato.Tooling;

namespace HotPotato.Cli.Deployment;

internal static class ProtocolTrace
{
	public static void Request(byte command, byte[] payload, Action<string, string, string, long?>? emit = null)
	{
		var name = command switch { 1 => "Upload", 2 => "Invoke", 3 => "Ping", _ => $"Unknown ({command})", };
		var details = command switch
		{
			1 when payload.Length >= 6 => $"{payload.Length} bytes (bytecode v{BinaryPrimitives.ReadUInt16LittleEndian(payload.AsSpan(4))})",
			1 => $"{payload.Length} bytes",
			2 => Invocation(payload),
			_ => "",
		};

		(emit ?? CliFeedback.Trace)("→", Message(name, details), "aqua", null);
	}

	public static void Response(byte command, byte status, string message, long elapsed, Action<string, string, string, long?>? emit = null)
	{
		var name = status switch { 128 => "Success", 255 => "Error", _ => $"Unknown ({status})", };
		var details = (command, status) switch
		{
			(1, 128) => "",
			(3, 128) => Capabilities(message),
			_ => message,
		};

		(emit ?? CliFeedback.Trace)("←", Message(name, details), status == 128 ? "green" : "red", elapsed);
	}

	private static string Capabilities(string message)
	{
		try
		{
			var capabilities = RuntimeCapabilities.Parse(message);
			var versions = string.Join(", ", capabilities.BytecodeVersions.Select(version => $"v{version}"));

			return $"Runtime {capabilities.ProductVersion}; bytecode {versions}; max image {capabilities.MaxImageBytes} bytes";
		}
		catch (IOException)
		{
			return message;
		}
	}

	private static string Message(string name, string details) => details.Length == 0 ? name : $"{name}: {details}";

	private static string Invocation(byte[] payload)
	{
		var fields = Encoding.UTF8.GetString(payload).Split('\0');

		return $"{fields[0]}({string.Join(", ", fields.Skip(1))})";
	}
}
