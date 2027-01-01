// ReSharper disable AccessToDisposedClosure

using System.IO.Pipes;
using System.Text;
using HotPotato.Cli.Deployment;
using NUnit.Framework;

namespace HotPotato.Cli.Tests;

public sealed class DeviceSessionTests
{
	[Test]
	public void PhysicalReservationIsSharedButRequestEndpointNamesTheWireProtocol()
	{
		const string port = "test-port";
		var reservation = DeviceSession.PipeName(port);
		var requests = DeviceSession.RequestPipeName(port);
		Assert.That(requests, Is.EqualTo(reservation + ".HPD2.requests"));
		Assert.That(requests, Is.Not.EqualTo(reservation + ".requests"));
	}

	[Test]
	public void ExclusiveReservationRejectsAnotherOwnerAndReleasesOnDispose()
	{
		var port = $"test-{Guid.NewGuid():N}";

		using (DeviceSession.ReserveExclusive(port))
		{
			Assert.That(() => DeviceSession.ReserveExclusive(port),
				Throws.TypeOf<IOException>().With.Message.Contains("already in use"));
		}

		using var next = DeviceSession.ReserveExclusive(port);
	}

	[TestCase(false)]
	[TestCase(true)]
	public async Task LocalWireForwardsResultOrError(bool fail)
	{
		var name = $"hotpotato-test-{Guid.NewGuid():N}";
		using var server = new NamedPipeServerStream(name,
			PipeDirection.InOut,
			1,
			PipeTransmissionMode.Byte,
			PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
		using var client = new NamedPipeClientStream(".",
			name,
			PipeDirection.InOut,
			PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
		using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
		var serve = Task.Run(async () =>
		{
			await server.WaitForConnectionAsync(timeout.Token);
			await DeviceSessionWire.Serve(server,
				(_, operation, payload, _) =>
				{
					Assert.That(operation, Is.EqualTo(2));
					Assert.That(Encoding.UTF8.GetString(payload), Is.EqualTo("Answer"));

					if (fail)
						throw new IOException("Unknown function");

					return Task.FromResult("42");
				});
		});
		await client.ConnectAsync(timeout.Token);
		Assert.That(DeviceSessionWire.WaitReady(client), Is.True);

		if (fail)
			Assert.That(() => DeviceSessionWire.Call(client, 2, [.. "Answer"u8], false),
				Throws.TypeOf<IOException>().With.Message.EqualTo("Unknown function"));
		else
			Assert.That(DeviceSessionWire.Call(client, 2, [.. "Answer"u8], false), Is.EqualTo("42"));

		await serve.WaitAsync(timeout.Token);
	}

	[TestCase(false)]
	[TestCase(true)]
	public async Task SharedSessionFailuresIncludeOperationAndPort(bool install)
	{
		var port = $"test-{Guid.NewGuid():N}";
		using var reservation = DeviceSession.ReserveExclusive(port);
		var name = DeviceSession.RequestPipeName(port);
		using var server = new NamedPipeServerStream(name,
			PipeDirection.InOut,
			1,
			PipeTransmissionMode.Byte,
			PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
		using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
		using var session = new DeviceSession(port, trace: false);
		var serve = Serve();
		var error = Assert.Throws<IOException>(() =>
		{
			if (install)
				_ = session.Install([]);
			else
				_ = session.Invoke([.. "Answer"u8]);
		});
		Assert.That(error!.Message, install
			? Does.Contain($"Install on {port} failed").And.Contain("The operation has timed out.")
			: Does.Contain($"Invoke on {port} failed").And.Contain("Unknown function"));

		await serve.WaitAsync(timeout.Token);

		async Task Serve()
		{
			await server.WaitForConnectionAsync(timeout.Token);
			await DeviceSessionWire.Serve(server,
				(_, operation, _, _) =>
				{
					Assert.That(operation, Is.EqualTo(install ? PersistentProtocol.Install : (byte)2));

					throw install ? new TimeoutException("The operation has timed out.") : new IOException("Unknown function");
				});
		}
	}

	[Test]
	public void LocalWireExplainsAnIncompleteResponse()
	{
		using var stream = new MemoryStream();
		Assert.That(() => DeviceSessionWire.Call(stream, 2, [.. "Answer"u8], false),
			Throws.TypeOf<IOException>().With.Message.Contains("local device session closed before returning a complete response"));
	}

	[Test]
	public async Task LocalWirePreservesRestartRequiredResponse()
	{
		var name = $"hotpotato-test-{Guid.NewGuid():N}";
		using var server = new NamedPipeServerStream(name,
			PipeDirection.InOut,
			1,
			PipeTransmissionMode.Byte,
			PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
		using var client = new NamedPipeClientStream(".",
			name,
			PipeDirection.InOut,
			PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
		using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
		var serve = Task.Run(async () =>
		{
			await server.WaitForConnectionAsync(timeout.Token);
			await DeviceSessionWire.Serve(server,
				(_, _, _, _) => throw new RestartRequiredException("Restart required"));
		});
		await client.ConnectAsync(timeout.Token);
		Assert.That(DeviceSessionWire.WaitReady(client), Is.True);
		Assert.That(() => DeviceSessionWire.Call(client, 1, [], false),
			Throws.TypeOf<RestartRequiredException>().With.Message.EqualTo("Restart required"));
		await serve.WaitAsync(timeout.Token);
	}

	[Test]
	public async Task NotificationsBroadcastToOtherWatchersAndAllForUnsolicitedEvents()
	{
		var name = $"hotpotato-test-{Guid.NewGuid():N}";
		using var hub = new DeviceNotifications(name);
		using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(5));
		var a = Guid.NewGuid();
		var b = Guid.NewGuid();
		var messagesA = System.Threading.Channels.Channel.CreateUnbounded<DeviceNotice>();
		var messagesB = System.Threading.Channels.Channel.CreateUnbounded<DeviceNotice>();
		var readyA = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var readyB = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var taskA = DeviceNotifications.Subscribe(name,
			a,
			value => messagesA.Writer.TryWrite(value),
			stop.Token,
			() => readyA.TrySetResult());
		var taskB = DeviceNotifications.Subscribe(name,
			b,
			value => messagesB.Writer.TryWrite(value),
			stop.Token,
			() => readyB.TrySetResult());

		try
		{
			await Task.WhenAll(readyA.Task, readyB.Task).WaitAsync(stop.Token);
			hub.Publish("ApplicationChanged: deadbeef", a);
			hub.Publish("RuntimeFault: test");
			hub.Publish(ProtocolTrace.Notification(new(134, 0, [])));
			hub.Publish("Backtrace: 0x1234", diagnostic: true);
			await hub.PublishDisconnect("DeviceDisconnected: test");

			Assert.That(await messagesA.Reader.ReadAsync(stop.Token),
				Is.EqualTo(new DeviceNotice("RuntimeFault: test")));
			Assert.That(await messagesB.Reader.ReadAsync(stop.Token),
				Is.EqualTo(new DeviceNotice("ApplicationChanged: deadbeef")));
			Assert.That(await messagesB.Reader.ReadAsync(stop.Token),
				Is.EqualTo(new DeviceNotice("RuntimeFault: test")));
			Assert.That(await messagesA.Reader.ReadAsync(stop.Token), Is.EqualTo(new DeviceNotice("RuntimeStarted")));
			Assert.That(await messagesB.Reader.ReadAsync(stop.Token), Is.EqualTo(new DeviceNotice("RuntimeStarted")));
			Assert.That(await messagesA.Reader.ReadAsync(stop.Token),
				Is.EqualTo(new DeviceNotice("Backtrace: 0x1234", Diagnostic: true)));
			Assert.That(await messagesB.Reader.ReadAsync(stop.Token),
				Is.EqualTo(new DeviceNotice("Backtrace: 0x1234", Diagnostic: true)));
			Assert.That(await messagesA.Reader.ReadAsync(stop.Token),
				Is.EqualTo(new DeviceNotice("DeviceDisconnected: test", true)));
			Assert.That(await messagesB.Reader.ReadAsync(stop.Token),
				Is.EqualTo(new DeviceNotice("DeviceDisconnected: test", true)));
		}
		finally
		{
			stop.Cancel();
			await Task.WhenAll(taskA, taskB);
		}
	}

	[TestCase(false, null, false)]
	[TestCase(false, 3, false)]
	[TestCase(false, 1, true)]
	[TestCase(false, 2, true)]
	[TestCase(true, null, true)]
	[TestCase(true, 3, true)]
	public void RuntimeStartInvalidatesEstablishedOrMutatingRequests(bool established,
		byte? pendingCommand,
		bool expected) =>
		Assert.That(SerialDeployment.ShouldInvalidateOnStart(established, pendingCommand), Is.EqualTo(expected));
}
