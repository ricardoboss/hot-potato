using HotPotato.Cli.Deployment;
using NUnit.Framework;

namespace HotPotato.Cli.Tests;

public sealed class SerialDiagnosticBufferTests
{
	[Test]
	public void CapturesPanicWithoutIncludingProtocolMagic()
	{
		var buffer = new SerialDiagnosticBuffer();
		ReadOnlySpan<byte> raw = "HP not a frame\r\nGuru Meditation: panic\r\nBacktrace: 0x1234\r\nHPD1"u8;
		var frames = 0;
		foreach (var value in raw)
			if (buffer.Scan(value, "HPD1"u8))
				frames++;

		Assert.That(frames, Is.EqualTo(1));
		Assert.That(buffer.Drain(), Is.EqualTo("HP not a frame\r\nGuru Meditation: panic\r\nBacktrace: 0x1234"));
		Assert.That(buffer.Drain(), Is.Empty);
	}

	[Test]
	public void BoundsUnframedOutputAndDropsControlBytes()
	{
		var buffer = new SerialDiagnosticBuffer(8);
		foreach (var value in "long prefix\x1b"u8)
			buffer.Scan(value, "HPD1"u8);
		foreach (var value in "12345678"u8)
			buffer.Scan(value, "HPD1"u8);

		Assert.That(buffer.Drain(), Is.EqualTo("12345678"));
	}

	[Test]
	public void DescribesResetNotification()
	{
		var notice = ProtocolTrace.Notification(new(134, 0, [7, 1, 0, 4, 8, 4, 0, 0, 32, 0, 0]));
		Assert.That(notice, Is.EqualTo("RuntimeStarted: reset: panic; main task stack 8192 bytes"));
	}
}
