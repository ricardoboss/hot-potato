using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Ports;
using System.Security.Cryptography;
using System.Text;
using HotPotato.Tooling;
using HotPotato.Bytecode;

namespace HotPotato.Cli.Deployment;

internal sealed class SerialDeployment : IDisposable
{
	private const int BaudRate = 115200;
	private static readonly TimeSpan ProgressTimeout = TimeSpan.FromSeconds(15);
	private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(65);
	private readonly SerialPort port;
	private readonly Lock state = new();
	private readonly CancellationTokenSource stop = new();
	private readonly Task reader;
	private readonly Action<DeploymentFrame> notify;
	private readonly Action<string> diagnostic;
	private readonly SerialDiagnosticBuffer unframed = new();
	private RuntimeCapabilities? capabilities;
	private byte[]? previousImage;
	private ImageDeploymentMode previousMode;
	private uint nextId;
	private uint pendingId;
	private byte pendingCommand;
	private bool established;
	private bool pendingTrace;
	private TaskCompletionSource<DeploymentFrame>? pending;
	private bool failed;
	private bool disposed;

	public SerialDeployment(string name, Action<DeploymentFrame> notify, Action<string> diagnostic)
	{
		this.notify = notify;
		this.diagnostic = diagnostic;
		port = new(name, BaudRate)
		{
			ReadTimeout = 250,
			WriteTimeout = 5000,
			DtrEnable = false,
			RtsEnable = false,
		};
		try
		{
			port.Open();
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
		{
			port.Dispose();

			throw new IOException($"Could not open serial device {name} at {BaudRate} baud: {exception.Message}", exception);
		}

		reader = Task.Run(ReadFrames);
	}

	public bool Healthy
	{
		get
		{
			lock (state)
				return !failed;
		}
	}

	public string Upload(byte[] image,
		bool full = false,
		Action<string, string, string, long?>? trace = null,
		Action<byte[]>? activated = null,
		bool restart = false)
	{
		capabilities ??= RuntimeCapabilities.Decode(RequestBytes(3, [], trace));
		var mode = capabilities.ValidateImage(image);

		if (restart && !capabilities.OptionalCommands.Contains((byte)5))
			throw new IOException("The runtime does not support hot restart. Update the device runtime first.");

		if (mode == ImageDeploymentMode.Standalone)
			throw new IOException(BytecodeEmitter.MissingEntryPoint);

		try
		{
			if (!restart &&
			    !full &&
			    mode != ImageDeploymentMode.Release &&
			    previousMode != ImageDeploymentMode.Release &&
			    previousImage is { } previous)
			{
				if (previous.AsSpan().SequenceEqual(image))
					return "Unchanged";

				if (capabilities.PatchVersions.Contains(ImageDelta.Version))
				{
					var patch = ImageDelta.Create(previous, image);

					if (patch.Length < image.Length)
					{
						try
						{
							ConfirmActivation(image, RequestActivation(4, patch, trace), activated);

							return $"Uploaded {patch.Length}-byte patch";
						}
						catch (PatchBaseMismatchException)
						{
							previousImage = null;
						}
					}
				}
			}

			ConfirmActivation(image, RequestActivation(restart ? (byte)5 : (byte)1, image, trace), activated);
			previousMode = mode;

			return restart ? $"Restarted application ({image.Length} bytes)" : $"Uploaded {image.Length} bytes";
		}
		catch (RestartRequiredException)
		{
			throw;
		}
		catch
		{
			previousImage = null;

			throw;
		}
	}

	public string Install(byte[] image, Action<string, string, string, long?>? trace, Action<byte[]>? activated)
	{
		capabilities ??= RuntimeCapabilities.Decode(RequestBytes(3, [], trace));
		PersistentProtocol.RequireInstallation(capabilities);

		var mode = capabilities.ValidateImage(image);
		if (mode == ImageDeploymentMode.Standalone)
			throw new IOException(BytecodeEmitter.MissingEntryPoint);

		try
		{
			ConfirmActivation(image, RequestActivation(PersistentProtocol.Install, image, trace), activated);
			previousMode = mode;

			return $"Installed {image.Length} bytes";
		}
		catch
		{
			previousImage = null;

			throw;
		}
	}

	private byte[] RequestActivation(byte command, byte[] payload, Action<string, string, string, long?>? trace)
	{
		var wait = Stopwatch.StartNew();
		while (true)
		{
			try
			{
				return RequestBytes(command, payload, trace);
			}
			catch (DeploymentBusyException) when (wait.Elapsed < TimeSpan.FromSeconds(65))
			{
				Thread.Sleep(TimeSpan.FromMilliseconds(250));
			}
		}
	}

	private void ConfirmActivation(byte[] image, byte[] hash, Action<byte[]>? activated)
	{
		var expected = SHA256.HashData(image);
		if (!expected.AsSpan().SequenceEqual(hash))
		{
			var exception = new IOException(
				$"Activation fingerprint mismatch: expected {ProtocolTrace.Fingerprint(expected)}, " +
				$"received {ProtocolTrace.Fingerprint(hash)}.");
			Fail(exception);

			throw exception;
		}

		previousImage = image;
		activated?.Invoke(hash);
	}

	public string Request(byte command, byte[] payload, Action<string, string, string, long?>? trace = null) =>
		Encoding.UTF8.GetString(RequestBytes(command, payload, trace));

	public string Inspect(Action<string, string, string, long?>? trace)
	{
		var payload = RequestBytes(3, [], trace);
		capabilities = RuntimeCapabilities.Decode(payload);

		return ProtocolTrace.Capabilities(payload);
	}

	public string OptionalRequest(byte command, byte[] payload, Action<string, string, string, long?>? trace = null)
	{
		capabilities ??= RuntimeCapabilities.Decode(RequestBytes(3, [], trace));

		if (!capabilities.OptionalCommands.Contains(command))
			throw new IOException($"The device runtime does not support {ProtocolTrace.CommandName(command)}. Update the runtime first.");

		return Request(command, payload, trace);
	}

	private byte[] RequestBytes(byte command, byte[] payload, Action<string, string, string, long?>? trace)
	{
		if (payload.Length > SerialFrameProtocol.MaxPayload)
			throw new IOException($"Payload exceeds {SerialFrameProtocol.MaxPayload} bytes.");

		var completion = new TaskCompletionSource<DeploymentFrame>(TaskCreationOptions.RunContinuationsAsynchronously);
		uint id;

		lock (state)
		{
			if (failed)
				throw new IOException("Device connection is closed.");

			if (pending is not null)
				throw new InvalidOperationException("Another device request is pending.");

			id = unchecked(++nextId);
			if (id == 0)
				id = ++nextId;

			pendingId = id;
			pendingCommand = command;
			pendingTrace = trace is not null;
			pending = completion;
		}

		var header = new byte[SerialFrameProtocol.HeaderSize];
		SerialFrameProtocol.Magic.CopyTo(header);
		header[4] = command;
		BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(5), (uint)payload.Length);
		BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(9), Checksum(payload));
		BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(13), id);
		if (trace is not null)
			ProtocolTrace.Request(command, payload, trace);

		var stopwatch = Stopwatch.StartNew();
		var phase = "writing the request header";
		DeploymentFrame response;

		try
		{
			port.Write(header, 0, header.Length);
			response = SerialFrameProtocol.ExchangePayload(payload,
				(bytes, offset, count) =>
				{
					phase = $"writing payload bytes {offset}–{offset + count} of {payload.Length}";
					port.Write(bytes, offset, count);
				},
				offset =>
				{
					var remaining = RequestTimeout - stopwatch.Elapsed;
					var timeout = remaining < ProgressTimeout ? remaining : ProgressTimeout;
					phase = offset < payload.Length
						? $"waiting for receive credit after {offset} of {payload.Length} bytes ({timeout.TotalSeconds:0.##} s limit)"
						: $"waiting for a response after {offset} bytes ({timeout.TotalSeconds:0.##} s limit)";
					if (timeout <= TimeSpan.Zero)
						throw new TimeoutException("Request exceeded its total time limit.");

					var frame = completion.Task.WaitAsync(timeout).GetAwaiter().GetResult();
					if (offset < payload.Length && frame.Kind == SerialFrameProtocol.ReceiveCredit)
						lock (state)
						{
							if (failed)
								throw new IOException("Device connection is closed.");

							completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
							pending = completion;
						}

					return frame;
				}, trace is null ? null : offset =>
					trace("←", $"Receive credit: {offset}/{payload.Length} bytes", "aqua", stopwatch.ElapsedMilliseconds));
		}
		catch (Exception exception) when (exception is IOException or TimeoutException or InvalidOperationException
		                                  or UnauthorizedAccessException)
		{
			var hint = trace is null ? " Use --trace-protocol for more detail." : "";
			if (command == 3 && exception is TimeoutException)
				hint += " Ensure the device firmware matches the CLI (HPD2 protocol).";
			var failure = new IOException(
				$"{ProtocolTrace.CommandName(command)} request #{id} failed while {phase} " +
				$"after {stopwatch.ElapsedMilliseconds} ms: {exception.Message}{hint}", exception);
			Fail(failure);

			throw failure;
		}
		finally
		{
			lock (state)
				pending = null;
		}

		if (trace is not null)
			ProtocolTrace.Response(command, response.Kind, response.Payload, stopwatch.ElapsedMilliseconds, trace);

		var deploy = command is 1 or 4 or 5 or PersistentProtocol.Install;

		return response.Kind switch
		{
			128 when !deploy => response.Payload,
			130 when deploy => response.Payload,
			129 => throw new PatchBaseMismatchException(Encoding.UTF8.GetString(response.Payload)),
			135 => throw new RestartRequiredException(Encoding.UTF8.GetString(response.Payload)),
			PersistentProtocol.Busy => throw new DeploymentBusyException(Encoding.UTF8.GetString(response.Payload)),
			255 => throw new IOException($"Runtime rejected {ProtocolTrace.CommandName(command)} request #{id}: " +
			                             Encoding.UTF8.GetString(response.Payload)),
			_ => throw new IOException($"Unexpected response status 0x{response.Kind:X2} for " +
			                           $"{ProtocolTrace.CommandName(command)} request #{id}."),
		};
	}

	private void ReadFrames()
	{
		try
		{
			var header = new byte[SerialFrameProtocol.HeaderSize];

			while (!stop.IsCancellationRequested)
			{
				int value;

				try
				{
					value = port.ReadByte();
				}
				catch (TimeoutException)
				{
					continue;
				}

				if (value < 0)
					throw new IOException("UART connection closed.");

				if (!unframed.Scan((byte)value, SerialFrameProtocol.Magic))
					continue;

				ReadExactly(header, 4);
				var length = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(5));

				if (length > SerialFrameProtocol.MaxPayload)
					throw new IOException($"Invalid response length {length} bytes (maximum {SerialFrameProtocol.MaxPayload}).");

				var payload = new byte[length];
				ReadExactly(payload, 0);

				if (Checksum(payload) != BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(9)))
					throw new IOException("Invalid response checksum.");

				var frame = new DeploymentFrame(header[4],
					BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(13)),
					payload);

				if (frame.CorrelationId == 0)
				{
					if (frame.Kind == 134 && ShouldInvalidateOnStart())
					{
						var details = ProtocolTrace.StartupDetails(frame.Payload);
						Fail(new IOException(details.Length == 0
							? "Runtime restarted."
							: $"Runtime restarted ({details})."));
					}
					else
						unframed.Clear();

					notify(frame);

					continue;
				}

				unframed.Clear();

				lock (state)
				{
					if (pending is null || pendingId != frame.CorrelationId || !pending.TrySetResult(frame))
						throw new IOException($"Unexpected response correlation ID {frame.CorrelationId}; " +
						                      (pending is null ? "no request is pending." : $"expected {pendingId}."));

					established = true;
				}
			}
		}
		catch (Exception exception) when (exception is IOException or TimeoutException or InvalidOperationException
			                                  or UnauthorizedAccessException)
		{
			Fail(exception);
		}
	}

	private bool ShouldInvalidateOnStart()
	{
		lock (state)
			return ShouldInvalidateOnStart(established, pending is null ? null : pendingCommand);
	}

	internal static bool ShouldInvalidateOnStart(bool established, byte? pendingCommand) =>
		established || pendingCommand is not (null or 3);

	private void Fail(Exception exception)
	{
		var raw = unframed.Drain();
		var report = false;

		lock (state)
		{
			if (failed)
				return;

			failed = true;

			if (raw.Length != 0)
			{
				if (pending is not null && pendingTrace)
					exception = new IOException(exception.Message + Environment.NewLine + raw, exception);
				else
					report = true;
			}

			_ = pending?.TrySetException(exception);
		}

		stop.Cancel();
		if (report)
			diagnostic(raw);
	}

	private void ReadExactly(byte[] buffer, int offset)
	{
		while (offset < buffer.Length)
		{
			var count = port.Read(buffer, offset, buffer.Length - offset);

			if (count <= 0)
				throw new IOException("Incomplete frame.");

			offset += count;
		}
	}

	private static uint Checksum(ReadOnlySpan<byte> payload)
	{
		var crc = uint.MaxValue;

		foreach (var value in payload)
		{
			crc ^= value;

			for (var bit = 0; bit < 8; bit++)
				crc = (crc >> 1) ^ (0xedb88320u & unchecked(0u - (crc & 1)));
		}

		return ~crc;
	}

	public void Dispose()
	{
		if (disposed)
			return;

		disposed = true;
		stop.Cancel();
		reader.GetAwaiter().GetResult();
		port.Dispose();
		stop.Dispose();
	}
}
