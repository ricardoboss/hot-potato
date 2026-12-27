using System.IO.Pipes;
using System.Text;
using HotPotato.Cli.Deployment;
using NUnit.Framework;

namespace HotPotato.Cli.Tests;

public sealed class DeviceSessionTests
{
	[Test]
	public void ExclusiveReservationRejectsAnotherOwnerAndReleasesOnDispose()
	{
		var port = $"test-{Guid.NewGuid():N}";
		using (DeviceSession.ReserveExclusive(port))
		{
			Assert.That(() => DeviceSession.ReserveExclusive(port), Throws.TypeOf<IOException>().With.Message.Contains("already in use"));
		}

		using var next = DeviceSession.ReserveExclusive(port);
	}

	[TestCase(false)]
	[TestCase(true)]
	public async Task LocalWireForwardsResultOrError(bool fail)
	{
		var name = $"hotpotato-test-{Guid.NewGuid():N}";
		using var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
		using var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
		using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
		var serve = Task.Run(async () =>
		{
			await server.WaitForConnectionAsync(timeout.Token);
			await DeviceSessionWire.Serve(server, (operation, payload, _) =>
			{
				Assert.That(operation, Is.EqualTo(2));
				Assert.That(Encoding.UTF8.GetString(payload), Is.EqualTo("Answer"));

				if (fail)
					throw new IOException("Unknown function");

				return "42";
			}, false);
		});
		await client.ConnectAsync(timeout.Token);
		Assert.That(DeviceSessionWire.WaitReady(client), Is.True);

		if (fail)
			Assert.That(() => DeviceSessionWire.Call(client, 2, "Answer"u8.ToArray(), false), Throws.TypeOf<IOException>().With.Message.EqualTo("Unknown function"));
		else
			Assert.That(DeviceSessionWire.Call(client, 2, "Answer"u8.ToArray(), false), Is.EqualTo("42"));

		await serve.WaitAsync(timeout.Token);
	}
}
