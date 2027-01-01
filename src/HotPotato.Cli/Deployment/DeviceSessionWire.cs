using System.Buffers.Binary;
using System.Text;
using System.Security.Cryptography;
using System.Threading.Channels;

namespace HotPotato.Cli.Deployment;

internal static class DeviceSessionWire
{
	private const byte Ready = 0;
	private const byte Trace = 1;
	private const byte Success = 2;
	private const byte Error = 3;
	private const byte RestartRequired = 4;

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

	public static string Call(Stream stream, byte operation, byte[] payload, bool trace, Guid origin = default)
	{
		if (payload.Length > SerialFrameProtocol.MaxPayload)
			throw new IOException($"Payload exceeds {SerialFrameProtocol.MaxPayload} bytes.");

		using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
		using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
		writer.Write(operation);
		writer.Write(trace);
		writer.Write(payload.Length);
		writer.Write(origin.ToByteArray());
		writer.Write(payload);
		writer.Flush();

		try
		{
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
					case RestartRequired:
						throw new RestartRequiredException(reader.ReadString());
					default:
						throw new IOException("Invalid local session response.");
				}
			}
		}
		catch (EndOfStreamException exception)
		{
			throw new IOException("The local device session closed before returning a complete response.", exception);
		}
	}

	public static async Task Serve(Stream stream,
		Func<Guid, byte, byte[], Action<string, string, string, long?>?, Task<string>> execute)
	{
		await stream.WriteAsync(new[]
		{
			Ready,
		});
		await stream.FlushAsync();
		var frames = Channel.CreateUnbounded<byte[]>(new()
		{
			SingleReader = true,
		});
		var sending = SendFrames(stream, frames.Reader);
		byte[]? sensitivePayload = null;

		try
		{
			using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
			var header = new byte[22];
			await stream.ReadExactlyAsync(header, timeout.Token);
			var operation = header[0];
			var clientTrace = header[1] != 0;
			var size = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(2));

			if (size is < 0 or > SerialFrameProtocol.MaxPayload)
				throw new IOException("Invalid local session payload size.");

			var origin = new Guid(header.AsSpan(6, 16));
			var payload = new byte[size];
			if (operation == WifiProtocol.Configure)
				sensitivePayload = payload;

			await stream.ReadExactlyAsync(payload, timeout.Token);

			void Emit(string direction, string message, string color, long? elapsed) =>
				frames.Writer.TryWrite(Encode(writer =>
				{
					writer.Write(Trace);
					writer.Write(direction);
					writer.Write(message);
					writer.Write(color);
					writer.Write(elapsed ?? -1);
				}));

			var result = await execute(origin, operation, payload, clientTrace ? Emit : null);
			_ = frames.Writer.TryWrite(Encode(writer =>
			{
				writer.Write(Success);
				writer.Write(result);
			}));
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or TimeoutException
			                                  or InvalidOperationException or ArgumentException
			                                  or OperationCanceledException)
		{
			_ = frames.Writer.TryWrite(Encode(writer =>
			{
				writer.Write(exception is RestartRequiredException ? RestartRequired : Error);
				writer.Write(exception.Message);
			}));
		}
		finally
		{
			if (sensitivePayload is not null)
				CryptographicOperations.ZeroMemory(sensitivePayload);

			frames.Writer.TryComplete();
			await sending;
		}
	}

	private static async Task SendFrames(Stream stream, ChannelReader<byte[]> frames)
	{
		await foreach (var frame in frames.ReadAllAsync())
		{
			await stream.WriteAsync(frame);
			await stream.FlushAsync();
		}
	}

	private static byte[] Encode(Action<BinaryWriter> write)
	{
		using var buffer = new MemoryStream();
		using var writer = new BinaryWriter(buffer, Encoding.UTF8, leaveOpen: true);
		write(writer);

		return buffer.ToArray();
	}
}
