using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Text;
using System.Threading.Channels;

namespace HotPotato.Cli.Deployment;

internal sealed class DeviceNotifications : IDisposable
{
	private readonly string name;
	private readonly CancellationTokenSource stop = new();
	private readonly ConcurrentDictionary<Guid, Channel<string>> subscribers = new();
	private readonly Task listener;

	public DeviceNotifications(string name)
	{
		this.name = name;
		listener = Task.Run(Listen);
	}

	public void Publish(string message, Guid except = default)
	{
		foreach (var (id, queue) in subscribers)
		{
			if (id != except && !queue.Writer.TryWrite(message.ReplaceLineEndings(" ")))
				queue.Writer.TryComplete();
		}
	}

	private async Task Listen()
	{
		var sessions = new List<Task>();
		try
		{
			while (!stop.IsCancellationRequested)
			{
				var pipe = new NamedPipeServerStream(name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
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
			var queue = Channel.CreateBounded<string>(32);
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

				await pipe.WriteAsync(new byte[] { 0, }, disconnected.Token);
				var monitor = MonitorDisconnect(pipe, disconnected);
				try
				{
					await using var writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true);
					await foreach (var message in queue.Reader.ReadAllAsync(disconnected.Token))
					{
						await writer.WriteLineAsync(message.AsMemory(), disconnected.Token);
						await writer.FlushAsync(disconnected.Token);
					}
				}
				finally
				{
					disconnected.Cancel();
					await monitor;
				}
			}
			catch (Exception exception) when (exception is IOException or OperationCanceledException or ObjectDisposedException)
			{
			}
			finally
			{
				if (id != Guid.Empty)
					_ = subscribers.TryRemove(new KeyValuePair<Guid, Channel<string>>(id, queue));
			}
		}
	}

	private static async Task MonitorDisconnect(Stream pipe, CancellationTokenSource disconnected)
	{
		try
		{
			_ = await pipe.ReadAsync(new byte[1], disconnected.Token);
		}
		catch (Exception exception) when (exception is IOException or OperationCanceledException or ObjectDisposedException)
		{
		}
		finally
		{
			disconnected.Cancel();
		}
	}

	public static async Task Subscribe(string name, Guid id, Action<string> receive, CancellationToken stop, Action? ready = null)
	{
		while (!stop.IsCancellationRequested)
		{
			await using var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
			try
			{
				await client.ConnectAsync(250, stop);
				await client.WriteAsync(id.ToByteArray(), stop);
				await client.ReadExactlyAsync(new byte[1], stop);
				ready?.Invoke();
				using var reader = new StreamReader(client, Encoding.UTF8, leaveOpen: true);
				while (await reader.ReadLineAsync(stop) is { } message)
					receive(message);
			}
			catch (Exception exception) when (exception is IOException or TimeoutException or OperationCanceledException)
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
