// ReSharper disable AccessToDisposedClosure

using System.IO.Pipes;
using HotPotato.Cli.Deployment;
using NUnit.Framework;

namespace HotPotato.Cli.Tests;

public sealed class WifiProtocolTests
{
	[Test]
	public void WaitReturnsWhenConnected()
	{
		Queue<string> statuses = new(["Wi-Fi connecting", "Wi-Fi connected"]);
		Assert.That(WifiProtocol.WaitForConnection(statuses.Dequeue, TimeSpan.FromSeconds(30), _ => { }),
			Is.EqualTo("Wi-Fi connected"));
	}

	[Test]
	public void WaitReportsTimeoutAndStartupErrors()
	{
		Assert.That(() => WifiProtocol.WaitForConnection(() => "Wi-Fi connecting", TimeSpan.Zero, _ => { }),
			Throws.TypeOf<TimeoutException>());
		Assert.That(() => WifiProtocol.WaitForConnection(() => "Wi-Fi saved; startup failed", TimeSpan.FromSeconds(30), _ => { }),
			Throws.InvalidOperationException);
	}

	[Test]
	public void EncodesVersionedByteLengthsAndValidatesCredentials()
	{
		Assert.That(WifiProtocol.Encode("tést", "fake-password"),
			Is.EqualTo((byte[])[1, 5, 13, .. "téstfake-password"u8]));
		Assert.That(() => WifiProtocol.Encode("", "fake-password"), Throws.ArgumentException);
		Assert.That(() => WifiProtocol.Encode(new('s', 33), "fake-password"), Throws.ArgumentException);
		Assert.That(() => WifiProtocol.Encode("test", "short"), Throws.ArgumentException);
		Assert.That(() => WifiProtocol.Encode("test", new('g', 64)), Throws.ArgumentException);
		Assert.That(WifiProtocol.Encode(new('s', 32), new('a', 64)).Length, Is.EqualTo(99));
	}

	[Test]
	public void DoesNotTraceCredentialsEvenIfConfigurationResponseEchoesThem()
	{
		var payload = WifiProtocol.Encode("private-ssid", "fake-password");
		List<string> messages = [];
		ProtocolTrace.Request(WifiProtocol.Configure, payload, (_, message, _, _) => messages.Add(message));
		ProtocolTrace.Response(WifiProtocol.Configure, 255, payload, 10, (_, message, _, _) => messages.Add(message));
		Assert.That(messages,
			Is.EqualTo(new[]
			{
				"Wi-Fi configure", "Error"
			}));
	}

	[TestCase(false)]
	[TestCase(true)]
	public async Task SharedSessionClearsServerCredentialBuffer(bool fail)
	{
		var name = $"hotpotato-wifi-test-{Guid.NewGuid():N}";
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
		var payload = WifiProtocol.Encode("test", "fake-password");
		byte[]? received = null;
		var serve = Task.Run(async () =>
		{
			await server.WaitForConnectionAsync(timeout.Token);
			await DeviceSessionWire.Serve(server,
				(_, operation, request, _) =>
				{
					Assert.That(operation, Is.EqualTo(WifiProtocol.Configure));
					Assert.That(request, Is.EqualTo(payload));
					received = request;

					if (fail)
						throw new IOException("Device storage unavailable");

					return Task.FromResult("Saved");
				});
		});
		await client.ConnectAsync(timeout.Token);
		Assert.That(DeviceSessionWire.WaitReady(client), Is.True);
		if (fail)
			Assert.That(() => DeviceSessionWire.Call(client, WifiProtocol.Configure, payload, false),
				Throws.TypeOf<IOException>());
		else
			Assert.That(DeviceSessionWire.Call(client, WifiProtocol.Configure, payload, false), Is.EqualTo("Saved"));

		await serve.WaitAsync(timeout.Token);
		Assert.That(received, Is.Not.Null);
		Assert.That(received, Is.All.EqualTo(0));
	}
}
