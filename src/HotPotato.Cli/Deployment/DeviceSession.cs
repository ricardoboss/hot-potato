using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;

namespace HotPotato.Cli.Deployment;

internal sealed class DeviceSession : IDisposable
{
	private readonly string port;
	private readonly string pipeName;
	private readonly bool trace;
	private readonly Lock gate = new();
	private readonly CancellationTokenSource stop = new();
	private NamedPipeServerStream? server;
	private SerialDeployment? serial;
	private Task? listener;

	public DeviceSession(string port, bool trace)
	{
		this.port = port;
		this.trace = trace;
		pipeName = PipeName(port);
		_ = TryOwn();
	}

	public static NamedPipeServerStream ReserveExclusive(string port)
	{
		try
		{
			return Reserve(PipeName(port));
		}
		catch (IOException exception)
		{
			throw new IOException($"Device {port} is already in use. Stop the active Hot Potato session before setup.", exception);
		}
	}

	public string Upload(byte[] image, bool full = false) => Execute(full ? (byte)3 : (byte)1, image);

	public string Invoke(byte[] arguments) => Execute(2, arguments);

	private string Execute(byte operation, byte[] payload)
	{
		var timeout = Stopwatch.StartNew();
		while (serial is null)
		{
			using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
			try
			{
				client.Connect(100);
				if (DeviceSessionWire.WaitReady(client))
					return DeviceSessionWire.Call(client, operation, payload, trace);
			}
			catch (TimeoutException) when (!client.IsConnected)
			{
				// No request has been sent yet.
			}

			if (TryOwn())
				break;

			if (timeout.ElapsedMilliseconds >= 10000)
				throw new IOException($"Device {port} is busy.");
		}

		return ExecuteOwned(operation, payload, trace ? CliFeedback.Trace : null);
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
			serial = new(port);
			server = reservation;
			listener = Task.Run(Listen);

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
		var pipe = server!;
		while (!stop.IsCancellationRequested)
		{
			try
			{
				await pipe.WaitForConnectionAsync(stop.Token);
				await DeviceSessionWire.Serve(pipe, (operation, payload, emit) => ExecuteOwned(operation, payload, emit), trace);
			}
			catch (OperationCanceledException) when (stop.IsCancellationRequested)
			{
				break;
			}
			catch (IOException)
			{
				// The local caller disconnected.
			}
			finally
			{
				if (pipe.IsConnected)
					pipe.Disconnect();
			}
		}
	}

	private string ExecuteOwned(byte operation, byte[] payload, Action<string, string, string, long?>? emit)
	{
		lock (gate)
		{
			return operation switch
			{
				1 or 3 => serial!.Upload(payload, operation == 3, emit),
				2 => serial!.Request(2, payload, emit),
				_ => throw new IOException("Unknown session operation."),
			};
		}
	}

	private static string PipeName(string port)
	{
		var normalized = OperatingSystem.IsWindows() ? port.ToUpperInvariant() : port;

		return "hotpotato.device.v1." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)));
	}

	private static NamedPipeServerStream Reserve(string name) =>
		new(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

	public void Dispose()
	{
		stop.Cancel();
		try
		{
			listener?.GetAwaiter().GetResult();
		}
		finally
		{
			serial?.Dispose();
			server?.Dispose();
			stop.Dispose();
		}
	}
}
