using System.Buffers.Binary;
using HotPotato.Cli.Deployment;
using NUnit.Framework;

namespace HotPotato.Cli.Tests;

public sealed class SerialFrameProtocolTests
{
	[TestCase(0)]
	[TestCase(1)]
	[TestCase(2048)]
	[TestCase(2049)]
	[TestCase(14381)]
	[TestCase(32768)]
	public void WaitsForEveryNonFinalWindowBeforeWritingMore(int length)
	{
		var payload = new byte[length];
		var sent = 0;
		var consumed = 0;
		var acknowledgements = 0;
		var result = SerialFrameProtocol.ExchangePayload(payload,
			(bytes, offset, count) =>
			{
				Assert.That(bytes, Is.SameAs(payload));
				Assert.That(offset, Is.EqualTo(consumed));
				Assert.That(count, Is.InRange(1, SerialFrameProtocol.ReceiveWindow));
				sent += count;
			},
			offset =>
			{
				Assert.That(offset, Is.EqualTo(sent));
				consumed = offset;
				if (offset == length)
					return new(130, 1, []);

				acknowledgements++;
				return Credit(offset);
			});
		Assert.That(result.Kind, Is.EqualTo(130));
		Assert.That(sent, Is.EqualTo(length));
		Assert.That(acknowledgements, Is.EqualTo(Math.Max(0, length - 1) / SerialFrameProtocol.ReceiveWindow));
	}

	[Test]
	public void RejectsWrongCreditAndNeverWritesFollowingWindow()
	{
		var payload = new byte[4096];
		var sent = 0;
		Assert.Throws<IOException>(() => SerialFrameProtocol.ExchangePayload(payload,
			(_, _, count) => sent += count,
			_ => Credit(1)));
		Assert.That(sent, Is.EqualTo(SerialFrameProtocol.ReceiveWindow));
	}

	[Test]
	public void StopsSendingWhenRuntimeRejectsIncompleteRequest()
	{
		var sent = 0;
		var rejected = new DeploymentFrame(255, 1, "out of memory"u8.ToArray());
		var response = SerialFrameProtocol.ExchangePayload(new byte[4096],
			(_, _, count) => sent += count,
			_ => rejected);
		Assert.That(response, Is.SameAs(rejected));
		Assert.That(sent, Is.EqualTo(SerialFrameProtocol.ReceiveWindow));
	}

	[Test]
	public void RejectsUnexpectedFinalCredit()
	{
		Assert.Throws<IOException>(() => SerialFrameProtocol.ExchangePayload(new byte[1],
			(_, _, _) => { },
			_ => Credit(1)));
	}

	private static DeploymentFrame Credit(int offset)
	{
		var payload = new byte[sizeof(uint)];
		BinaryPrimitives.WriteUInt32LittleEndian(payload, (uint)offset);

		return new(SerialFrameProtocol.ReceiveCredit, 1, payload);
	}
}
