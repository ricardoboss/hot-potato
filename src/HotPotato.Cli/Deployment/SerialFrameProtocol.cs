using System.Buffers.Binary;

namespace HotPotato.Cli.Deployment;

internal static class SerialFrameProtocol
{
	public const int ReceiveWindow = 2 * 1024;
	public const byte ReceiveCredit = 137;
	public const int HeaderSize = 17;
	public const int MaxPayload = 32 * 1024;
	public static ReadOnlySpan<byte> Magic => "HPD2"u8;

	// Each write fits the device's receive buffer even while application callbacks run.
	public static DeploymentFrame ExchangePayload(byte[] payload, Action<byte[], int, int> write,
		Func<int, DeploymentFrame> receive, Action<int>? credited = null)
	{
		var offset = 0;
		while (offset < payload.Length)
		{
			var count = Math.Min(ReceiveWindow, payload.Length - offset);
			write(payload, offset, count);
			offset += count;
			if (offset == payload.Length)
				break;

			var credit = receive(offset);
			if (credit.Kind == 255)
				return credit;

			if (credit.Kind != ReceiveCredit || credit.Payload.Length != sizeof(uint) ||
			    BinaryPrimitives.ReadUInt32LittleEndian(credit.Payload) != (uint)offset)
				throw new IOException($"Invalid receive credit after {offset} of {payload.Length} payload bytes.");

			credited?.Invoke(offset);
		}

		var response = receive(offset);
		if (response.Kind == ReceiveCredit)
			throw new IOException("Unexpected receive credit after the complete payload.");

		return response;
	}
}
