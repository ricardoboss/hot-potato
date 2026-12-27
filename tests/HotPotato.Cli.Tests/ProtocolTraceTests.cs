using System.Text;
using HotPotato.Cli.Deployment;
using NUnit.Framework;

namespace HotPotato.Cli.Tests;

[NonParallelizable]
public sealed class ProtocolTraceTests
{
	[Test]
	public void ShowsDecodedMessagesAndResponseTimingWithoutWireMetadata()
	{
		var previous = Console.Error;
		using var output = new StringWriter();
		try
		{
			Console.SetError(output);
			ProtocolTrace.Request(3, []);
			ProtocolTrace.Response(3, 128, "Hot Potato; runtime test; bytecode 1,2; max image 32768 bytes", 11);
			ProtocolTrace.Request(1, [72, 80, 66, 67, 1, 0, ]);
			ProtocolTrace.Response(1, 128, "Uploaded 6 bytes", 28);
			ProtocolTrace.Request(2, Encoding.UTF8.GetBytes("Fibonacci\0" + "10"));
			ProtocolTrace.Response(2, 128, "55", 6);
			ProtocolTrace.Response(2, 255, "Invalid argument", 10);
		}
		finally
		{
			Console.SetError(previous);
		}

		Assert.That(output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries), Is.EqualTo(new[]
		{
			"→ Ping",
			"← Success: Runtime test; bytecode v1, v2; max image 32768 bytes · 11 ms",
			"→ Upload: 6 bytes (bytecode v1)",
			"← Success · 28 ms",
			"→ Invoke: Fibonacci(10)",
			"← Success: 55 · 6 ms",
			"← Error: Invalid argument · 10 ms",
		}));
	}
}
