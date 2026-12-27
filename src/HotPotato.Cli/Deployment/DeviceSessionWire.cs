using System.Buffers.Binary;
using System.Text;

namespace HotPotato.Cli.Deployment;

internal static class DeviceSessionWire
{
	private const int MaxPayload = 32 * 1024;
	private const byte Ready = 0;
	private const byte Trace = 1;
	private const byte Success = 2;
	private const byte Error = 3;

	public static bool WaitReady(Stream stream)
	{
		using var timeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(250));
		var ready = new byte[1];
		try
		{
			stream.ReadExactlyAsync(ready, timeout.Token).AsTask().GetAwaiter().GetResult();

			return ready[0] == Ready;
		}
		catch (Exception exception) when (exception is IOException or OperationCanceledException)
		{
			return false;
		}
	}

	public static string Call(Stream stream, byte operation, byte[] payload, bool trace)
	{
		if (payload.Length > MaxPayload)
			throw new IOException($"Payload exceeds {MaxPayload} bytes.");

		using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
		using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
		writer.Write(operation);
		writer.Write(trace);
		writer.Write(payload.Length);
		writer.Write(payload);
		writer.Flush();

		while (true)
		{
			switch (reader.ReadByte())
			{
				case Trace:
					var direction = reader.ReadString();
					var message = reader.ReadString();
					var color = reader.ReadString();
					var elapsed = reader.ReadInt64();
					CliFeedback.Trace(direction, message, color, elapsed < 0 ? null : elapsed);
					break;
				case Success:
					return reader.ReadString();
				case Error:
					throw new IOException(reader.ReadString());
				default:
					throw new IOException("Invalid local session response.");
			}
		}
	}

	public static async Task Serve(Stream stream, Func<byte, byte[], Action<string, string, string, long?>?, string> execute, bool trace)
	{
		using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
		try
		{
			writer.Write(Ready);
			writer.Flush();
			using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
			var header = new byte[6];
			await stream.ReadExactlyAsync(header, timeout.Token);
			var operation = header[0];
			var clientTrace = header[1] != 0;
			var size = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(2));
			if (size is < 0 or > MaxPayload)
				throw new IOException("Invalid local session payload size.");

			var payload = new byte[size];
			await stream.ReadExactlyAsync(payload, timeout.Token);
			void Emit(string direction, string message, string color, long? elapsed)
			{
				if (trace)
					CliFeedback.Trace(direction, message, color, elapsed);

				if (clientTrace)
				{
					writer.Write(Trace);
					writer.Write(direction);
					writer.Write(message);
					writer.Write(color);
					writer.Write(elapsed ?? -1);
					writer.Flush();
				}
			}

			var result = execute(operation, payload, trace || clientTrace ? Emit : null);
			writer.Write(Success);
			writer.Write(result);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or TimeoutException or InvalidOperationException or ArgumentException or OperationCanceledException)
		{
			writer.Write(Error);
			writer.Write(exception.Message);
		}

		writer.Flush();
	}
}
