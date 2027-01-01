using System.Buffers.Binary;
using System.Text;
using HotPotato.Tooling;

namespace HotPotato.Cli.Deployment;

internal static class ProtocolTrace
{
	public static string CommandName(byte command) => command switch
	{
		1 => "Upload", 2 => "Invoke", 3 => "Ping", 4 => "Patch", 5 => "Restart",
		WifiProtocol.Configure => "Wi-Fi configure",
		WifiProtocol.Status => "Wi-Fi status",
		WifiProtocol.Forget => "Wi-Fi forget",
		TimeProtocol.Configure => "NTP configure",
		TimeProtocol.Status => "Time status",
		TimeProtocol.Offset => "Local UTC offset",
		PersistentProtocol.Install => "Install",
		PersistentProtocol.Status => "Installed application status",
		_ => $"Unknown ({command})",
	};

	public static void Request(byte command, byte[] payload, Action<string, string, string, long?>? emit = null)
	{
		var name = CommandName(command);
		var details = command switch
		{
			1 or 5 or PersistentProtocol.Install when payload.Length >= 6 =>
				$"{payload.Length} bytes (bytecode v{BinaryPrimitives.ReadUInt16LittleEndian(payload.AsSpan(4))})",
			1 or 5 or PersistentProtocol.Install => $"{payload.Length} bytes",
			2 => Invocation(payload),
			4 when payload.Length >= ImageDelta.HeaderSize =>
				$"{payload.Length} bytes → {BinaryPrimitives.ReadUInt16LittleEndian(payload.AsSpan(65))} bytes",
			_ => "",
		};

		(emit ?? CliFeedback.Trace)("→", Message(name, details), "aqua", null);
	}

	public static void Response(byte command,
		byte status,
		byte[] payload,
		long elapsed,
		Action<string, string, string, long?>? emit = null)
	{
		var name = status switch
		{
			128 => "Success", 129 => "Base mismatch",
			135 => "Restart required", PersistentProtocol.Busy => "Waiting for native work", 130 => "ApplicationChanged", 255 => "Error",
			_ => $"Unknown ({status})",
		};
		var details = (command, status) switch
		{
			(1 or 4 or 5 or PersistentProtocol.Install, 130) => Fingerprint(payload),
			(3, 128) => Capabilities(payload),
			(WifiProtocol.Configure, _) => "",
			_ => Encoding.UTF8.GetString(payload),
		};

		(emit ?? CliFeedback.Trace)("←", Message(name, details), status is 128 or 130 ? "green" : "red", elapsed);
	}

	public static string Fingerprint(byte[] payload) => payload.Length == 32
		? Convert.ToHexString(payload.AsSpan(0, 6)).ToLowerInvariant()
		: "Invalid image fingerprint";

	public static string Notification(DeploymentFrame frame) => frame.Kind switch
	{
		131 => $"RuntimeFault: {Encoding.UTF8.GetString(frame.Payload)}",
		132 => $"ApplicationCrashed: {Encoding.UTF8.GetString(frame.Payload)}",
		133 => $"ApplicationOutput: {Encoding.UTF8.GetString(frame.Payload)}",
		134 => Message("RuntimeStarted", StartupDetails(frame.Payload)),
		130 => Message("ApplicationChanged", Fingerprint(frame.Payload)),
		_ => $"Unknown notification ({frame.Kind})",
	};

	internal static string StartupDetails(byte[] payload)
	{
		try
		{
			return RuntimeBootDiagnostics.Decode(payload).Describe();
		}
		catch (IOException)
		{
			return "Invalid boot diagnostics";
		}
	}

	internal static string Capabilities(byte[] payload)
	{
		try
		{
			var capabilities = RuntimeCapabilities.Decode(payload);
			var versions = string.Join(", ", capabilities.BytecodeVersions.Select(version => $"v{version}"));

			var patch = capabilities.PatchVersions.Count > 0
				? $"; patch {string.Join(", ", capabilities.PatchVersions.Select(version => $"v{version}"))}"
				: "";

			return
				$"Runtime {capabilities.ProductVersion}; bytecode {versions}{patch}; " +
				$"max image {capabilities.MaxImageBytes} bytes" +
				(capabilities.BootDiagnostics.Describe() is { Length: > 0, } boot ? $"; {boot}" : "");
		}
		catch (IOException)
		{
			return "Invalid runtime capabilities";
		}
	}

	private static string Message(string name, string details) => details.Length == 0 ? name : $"{name}: {details}";

	private static string Invocation(byte[] payload)
	{
		var fields = Encoding.UTF8.GetString(payload).Split('\0');

		return $"{fields[0]}({string.Join(", ", fields.Skip(1))})";
	}
}
