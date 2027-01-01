using System.Buffers.Text;
using System.Diagnostics;
using System.IO.Pipes;
using System.IO.Ports;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Channels;

namespace HotPotato.Cli.Deployment;

internal sealed class DeviceSession : IDisposable
{
	private readonly string port;
	private readonly string pipeName;
	private readonly string wirePipeName;
	private readonly bool trace;
	private readonly Guid origin = Guid.NewGuid();
	private readonly Channel<SessionRequest> queue =
		Channel.CreateUnbounded<SessionRequest>(new()
		{
			SingleReader = true,
		});
	private readonly CancellationTokenSource stop = new();
	private NamedPipeServerStream? server;
	private SerialDeployment? serial;
	private Task? listener;
	private Task? worker;
	private Task? portMonitor;
	private volatile bool disconnected;
	private DeviceNotifications? notifications;
	private readonly Task? subscription;

	public DeviceSession(string port, bool trace, bool watch = false, Action? onDisconnect = null)
	{
		this.port = port;
		this.trace = trace;
		pipeName = PipeName(port);
		wirePipeName = WirePipeName(pipeName);
		_ = TryOwn();
		if (watch)
			subscription = DeviceNotifications.Subscribe(wirePipeName + ".events",
				origin,
				notice =>
				{
					if (!notice.Diagnostic || trace)
						CliFeedback.Trace("←", notice.Message, "yellow");
					if (notice.Disconnected)
						onDisconnect?.Invoke();
				},
				stop.Token);
	}

	public static NamedPipeServerStream ReserveExclusive(string port)
	{
		try
		{
			return Reserve(PipeName(port));
		}
		catch (IOException exception)
		{
			throw new IOException($"Device {port} is already in use. Stop the active Hot Potato session before setup.",
				exception);
		}
	}

	public string Upload(byte[] image, bool full = false, bool restart = false) =>
		Execute(restart ? (byte)4 : full ? (byte)3 : (byte)1, image);

	public string Install(byte[] image) => Execute(PersistentProtocol.Install, image);

	public string InstalledStatus() => Execute(PersistentProtocol.Status, []);

	public string Invoke(byte[] arguments) => Execute(2, arguments);

	public string Inspect() => Execute(9, []);

	public string ConfigureWifi(byte[] credentials) => Execute(WifiProtocol.Configure, credentials);

	public string WifiStatus() => Execute(WifiProtocol.Status, []);

	public string ForgetWifi() => Execute(WifiProtocol.Forget, []);

	public string ConfigureTime(byte[] timeServer) => Execute(TimeProtocol.Configure, timeServer);

	public string TimeStatus() => Execute(TimeProtocol.Status, []);

	public string ConfigureTimeOffset(byte[] offset) => Execute(TimeProtocol.Offset, offset);

	private string Execute(byte operation, byte[] payload)
	{
		try
		{
			return ExecuteRequest(operation, payload);
		}
		catch (Exception exception) when (exception is not RestartRequiredException &&
		                                  exception is IOException or TimeoutException or UnauthorizedAccessException
			                                  or InvalidOperationException or ArgumentException)
		{
			var name = operation switch
			{
				3 => "Full upload",
				4 => "Restart",
				9 => "Inspect",
				_ => ProtocolTrace.CommandName(operation),
			};
			throw new IOException($"{name} on {port} failed: {exception.Message}", exception);
		}
	}

	private string ExecuteRequest(byte operation, byte[] payload)
	{
		var timeout = Stopwatch.StartNew();

		while (serial is null)
		{
			using var client = new NamedPipeClientStream(".",
				wirePipeName + ".requests",
				PipeDirection.InOut,
				PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

			try
			{
				client.Connect(100);

				if (DeviceSessionWire.WaitReady(client))
					return DeviceSessionWire.Call(client, operation, payload, trace, origin);
			}
			catch (TimeoutException) when (!client.IsConnected)
			{
				// No request has been sent yet.
			}

			if (TryOwn())
				break;

			if (timeout.ElapsedMilliseconds >= 10000)
				throw new IOException("Could not acquire the matching device session within 10 seconds. Stop any other or older Hot Potato session.");
		}

		return ExecuteOwned(origin, operation, payload, trace ? CliFeedback.Trace : null).GetAwaiter().GetResult();
	}

	private bool TryOwn()
	{
		NamedPipeServerStream reservation;

		try
		{
			reservation = Reserve(pipeName);
		}
		catch (IOException)
		{
			return false;
		}

		try
		{
			serial = new(port, OnNotification, OnDiagnostic);
			notifications = new(wirePipeName + ".events");
			server = reservation;
			worker = Task.Run(ProcessQueue);
			listener = Task.Run(Listen);
			portMonitor = MonitorPort();

			return true;
		}
		catch
		{
			reservation.Dispose();

			throw;
		}
	}

	private async Task Listen()
	{
		var sessions = new List<Task>();

		try
		{
			while (!stop.IsCancellationRequested)
			{
				var pipe = new NamedPipeServerStream(wirePipeName + ".requests",
					PipeDirection.InOut,
					NamedPipeServerStream.MaxAllowedServerInstances,
					PipeTransmissionMode.Byte,
					PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

				try
				{
					await pipe.WaitForConnectionAsync(stop.Token);
				}
				catch
				{
					await pipe.DisposeAsync();

					throw;
				}

				sessions.RemoveAll(task => task.IsCompleted);
				sessions.Add(Serve(pipe));
			}
		}
		catch (OperationCanceledException) when (stop.IsCancellationRequested)
		{
		}
		finally
		{
			await Task.WhenAll(sessions);
		}
	}

	private async Task Serve(NamedPipeServerStream pipe)
	{
		await using (pipe)
		{
			try
			{
				await DeviceSessionWire.Serve(pipe, ExecuteOwned);
			}
			catch (IOException)
			{
			}
		}
	}

	private Task<string> ExecuteOwned(Guid sender,
		byte operation,
		byte[] payload,
		Action<string, string, string, long?>? emit)
	{
		if (disconnected)
			throw new IOException($"Device {port} disconnected.");

		var completion = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);

		if (!queue.Writer.TryWrite(new(sender, operation, payload, emit, completion)))
			throw new IOException("Device connection is closed.");

		return completion.Task;
	}

	private async Task ProcessQueue()
	{
		await foreach (var request in queue.Reader.ReadAllAsync())
		{
			try
			{
				if (disconnected)
					throw new IOException($"Device {port} disconnected.");

				if (!serial!.Healthy)
				{
					serial.Dispose();
					serial = new(port, OnNotification, OnDiagnostic);
				}

				var result = request.Operation switch
				{
					1 or 3 or 4 => serial.Upload(request.Payload,
						request.Operation == 3,
						request.Trace,
						hash => notifications?.Publish($"ApplicationChanged: {ProtocolTrace.Fingerprint(hash)}",
							request.Origin),
						request.Operation == 4),
					PersistentProtocol.Install => serial.Install(request.Payload,
						request.Trace,
						hash => notifications?.Publish($"ApplicationChanged: {ProtocolTrace.Fingerprint(hash)}", request.Origin)),
					PersistentProtocol.Status => serial.OptionalRequest(request.Operation, request.Payload, request.Trace),
					2 => serial.Request(2, request.Payload, request.Trace),
					9 => serial.Inspect(request.Trace),
					WifiProtocol.Configure or WifiProtocol.Status or WifiProtocol.Forget or TimeProtocol.Configure or
					TimeProtocol.Status or TimeProtocol.Offset =>
						serial.OptionalRequest(request.Operation, request.Payload, request.Trace),
					_ => throw new IOException("Unknown session operation."),
				};
				_ = request.Completion.TrySetResult(result);
			}
			catch (Exception exception)
			{
				_ = request.Completion.TrySetException(exception);
			}
		}
	}

	private async Task MonitorPort()
	{
		using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));

		try
		{
			while (await timer.WaitForNextTickAsync(stop.Token))
			{
				if (SerialPort.GetPortNames()
				    .Contains(port,
					    OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal))
					continue;

				disconnected = true;
				if (notifications is not null)
					await notifications.PublishDisconnect($"DeviceDisconnected: {port}");

				return;
			}
		}
		catch (OperationCanceledException) when (stop.IsCancellationRequested)
		{
		}
	}

	private void OnDiagnostic(string message) => notifications?.Publish(message, diagnostic: true);

	private void OnNotification(DeploymentFrame frame) =>
		notifications?.Publish(ProtocolTrace.Notification(frame));

	internal static string PipeName(string port)
	{
		var normalized = OperatingSystem.IsWindows() ? port.ToUpperInvariant() : port;

		var hash = SHA256.HashData(Encoding.UTF8.GetBytes(normalized));
		var key = OperatingSystem.IsWindows() ? Convert.ToHexString(hash) : Base64Url.EncodeToString(hash);

		return "hotpotato.device.v1." + key;
	}

	// Keep one physical-port reservation across protocol versions, but never forward requests to an old wire session.
	private static string WirePipeName(string reservation) => reservation + "." + Encoding.ASCII.GetString(SerialFrameProtocol.Magic);

	internal static string RequestPipeName(string port) => WirePipeName(PipeName(port)) + ".requests";

	private static NamedPipeServerStream Reserve(string name) =>
		new(name,
			PipeDirection.InOut,
			1,
			PipeTransmissionMode.Byte,
			PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

	public void Dispose()
	{
		stop.Cancel();

		try
		{
			subscription?.GetAwaiter().GetResult();
			listener?.GetAwaiter().GetResult();
			portMonitor?.GetAwaiter().GetResult();
			queue.Writer.TryComplete();
			worker?.GetAwaiter().GetResult();
		}
		finally
		{
			serial?.Dispose();
			notifications?.Dispose();
			server?.Dispose();
			stop.Dispose();
		}
	}
}
