using System.Buffers.Binary;

namespace HotPotato.Tooling;

public sealed record RuntimeBootDiagnostics(DeviceResetCause? ResetCause, uint? MainStackBytes)
{
	public static RuntimeBootDiagnostics Decode(ReadOnlySpan<byte> payload)
	{
		DeviceResetCause? reason = null;
		uint? stack = null;

		while (!payload.IsEmpty)
		{
			if (payload.Length < 3)
				throw new IOException("Incomplete boot diagnostics.");

			var tag = payload[0];
			var length = BinaryPrimitives.ReadUInt16LittleEndian(payload[1..3]);
			payload = payload[3..];

			if (length > payload.Length)
				throw new IOException("Incomplete boot diagnostics field.");

			var value = payload[..length];

			switch (tag)
			{
				case 7 when length == 1 && reason is null:
					reason = (DeviceResetCause)value[0];

					break;
				case 8 when length == 4 && stack is null:
					stack = BinaryPrimitives.ReadUInt32LittleEndian(value);

					break;
				case 7 or 8:
					throw new IOException("Invalid boot diagnostics field.");
			}

			payload = payload[length..];
		}

		return new(reason, stack);
	}

	public string Describe()
	{
		var parts = new List<string>();
		if (ResetCause is { } cause)
			parts.Add($"reset: {cause switch
			{
				DeviceResetCause.PowerOn => "power-on",
				DeviceResetCause.Brownout => "brownout",
				DeviceResetCause.PowerGlitch => "power glitch",
				DeviceResetCause.Panic => "panic",
				DeviceResetCause.InterruptWatchdog => "interrupt watchdog",
				DeviceResetCause.TaskWatchdog => "task watchdog",
				DeviceResetCause.CpuLockup => "CPU lockup",
				DeviceResetCause.DeepSleep => "deep sleep",
				_ => cause.ToString().ToLowerInvariant(),
			}}");

		if (MainStackBytes is { } bytes)
			parts.Add($"main task stack {bytes} bytes");

		return string.Join("; ", parts);
	}
}
