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
			ProtocolTrace.Request(1, [72, 80, 66, 67, 1, 0, ]);
			ProtocolTrace.Request(2, Encoding.UTF8.GetBytes("Fibonacci\0" + "10"));
			ProtocolTrace.Response(128, "55", 6);
			ProtocolTrace.Response(255, "Invalid argument", 10);
		}
		finally
		{
			Console.SetError(previous);
		}

		Assert.That(output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries), Is.EqualTo(new[]
		{
			"→ Ping",
			"→ Upload: Bytecode 1",
			"→ Invoke: Fibonacci(10)",
			"← Success: 55 · 6 ms",
			"← Error: Invalid argument · 10 ms",
		}));
	}
}
