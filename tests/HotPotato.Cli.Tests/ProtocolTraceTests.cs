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
			ProtocolTrace.Response(3,
				128,
				[1, 4, 0, 116, 101, 115, 116, 2, 4, 0, 1, 0, 2, 0, 3, 1, 0, 1, 4, 4, 0, 0, 128, 0, 0],
				11);
			ProtocolTrace.Request(1, [72, 80, 66, 67, 1, 0]);
			ProtocolTrace.Response(1, 130, new byte[32], 28);
			ProtocolTrace.Request(2, Encoding.UTF8.GetBytes("Fibonacci\0" + "10"));
			ProtocolTrace.Response(2, 128, [.. "55"u8], 6);
			ProtocolTrace.Response(2, 255, [.. "Invalid argument"u8], 10);
		}
		finally
		{
			Console.SetError(previous);
		}

		Assert.That(output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries),
			Is.EqualTo(new[]
			{
				"→ Ping", "← Success: Runtime test; bytecode v1, v2; patch v1; max image 32768 bytes · 11 ms",
				"→ Upload: 6 bytes (bytecode v1)", "← ApplicationChanged: 000000000000 · 28 ms",
				"→ Invoke: Fibonacci(10)", "← Success: 55 · 6 ms", "← Error: Invalid argument · 10 ms",
			}));
	}
}
