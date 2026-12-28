using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Text;
using System.Threading.Channels;

namespace HotPotato.Cli.Deployment;

internal sealed class DeviceNotifications : IDisposable
{
	private readonly string name;
	private readonly CancellationTokenSource stop = new();
	private readonly ConcurrentDictionary<Guid, Channel<DeviceNotice>> subscribers = new();
	private readonly Task listener;

	public DeviceNotifications(string name)
	{
		this.name = name;
		listener = Task.Run(Listen);
	}

	public void Publish(string message, Guid except = default, bool diagnostic = false)
	{
		foreach (var (id, queue) in subscribers)
		{
			if (id != except && !queue.Writer.TryWrite(new(message, Diagnostic: diagnostic)))
				queue.Writer.TryComplete();
		}
	}

	public async Task PublishDisconnect(string message)
	{
		var pending = new List<Task>();

		foreach (var queue in subscribers.Values)
		{
			var sent = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			if (queue.Writer.TryWrite(new(message, true, sent)))
				pending.Add(sent.Task);
			else
				queue.Writer.TryComplete();
		}

		try
		{
			await Task.WhenAll(pending).WaitAsync(TimeSpan.FromSeconds(1));
		}
		catch (TimeoutException)
		{
		}
	}

	private async Task Listen()
	{
		var sessions = new List<Task>();

		try
		{
			while (!stop.IsCancellationRequested)
			{
				var pipe = new NamedPipeServerStream(name,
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
			var id = Guid.Empty;
			var queue = Channel.CreateBounded<DeviceNotice>(32);
			using var disconnected = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);

			try
			{
				var bytes = new byte[16];

				using (var handshake = CancellationTokenSource.CreateLinkedTokenSource(stop.Token))
				{
					handshake.CancelAfter(TimeSpan.FromSeconds(5));
					await pipe.ReadExactlyAsync(bytes, handshake.Token);
				}

				id = new(bytes);

				if (!subscribers.TryAdd(id, queue))
					return;

				await pipe.WriteAsync(new byte[]
					{
						0,
					},
					disconnected.Token);
				var monitor = MonitorDisconnect(pipe, disconnected);

				try
				{
					await foreach (var message in queue.Reader.ReadAllAsync(disconnected.Token))
					{
						var payload = Encoding.UTF8.GetBytes(message.Message);
						var header = new byte[5];
						header[0] = message.Disconnected ? (byte)1 : message.Diagnostic ? (byte)2 : (byte)0;
						BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(1), payload.Length);
						await pipe.WriteAsync(header, disconnected.Token);
						await pipe.WriteAsync(payload, disconnected.Token);
						await pipe.FlushAsync(disconnected.Token);
						_ = message.Sent?.TrySetResult();
					}
				}
				finally
				{
					disconnected.Cancel();
					await monitor;
				}
			}
			catch (Exception exception) when (exception is IOException or OperationCanceledException
				                                  or ObjectDisposedException)
			{
			}
			finally
			{
				if (id != Guid.Empty)
					_ = subscribers.TryRemove(new KeyValuePair<Guid, Channel<DeviceNotice>>(id, queue));
			}
		}
	}

	private static async Task MonitorDisconnect(Stream pipe, CancellationTokenSource disconnected)
	{
		try
		{
			_ = await pipe.ReadAsync(new byte[1], disconnected.Token);
		}
		catch (Exception exception) when (exception is IOException or OperationCanceledException
			                                  or ObjectDisposedException)
		{
		}
		finally
		{
			disconnected.Cancel();
		}
	}

	public static async Task Subscribe(string name,
		Guid id,
		Action<DeviceNotice> receive,
		CancellationToken stop,
		Action? ready = null)
	{
		while (!stop.IsCancellationRequested)
		{
			await using var client = new NamedPipeClientStream(".",
				name,
				PipeDirection.InOut,
				PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

			try
			{
				await client.ConnectAsync(250, stop);
				await client.WriteAsync(id.ToByteArray(), stop);
				await client.ReadExactlyAsync(new byte[1], stop);
				ready?.Invoke();

				while (!stop.IsCancellationRequested)
				{
					var header = new byte[5];
					await client.ReadExactlyAsync(header, stop);
					var length = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(1));

					if (length is < 0 or > 65536)
						throw new IOException("Invalid notification size.");

					var payload = new byte[length];
					await client.ReadExactlyAsync(payload, stop);
					receive(new(Encoding.UTF8.GetString(payload), header[0] == 1, Diagnostic: header[0] == 2));
				}
			}
			catch (Exception exception) when
				(exception is IOException or TimeoutException or OperationCanceledException)
			{
			}
		}
	}

	public void Dispose()
	{
		stop.Cancel();
		listener.GetAwaiter().GetResult();
		stop.Dispose();
	}
}
