using System.Text;

namespace HotPotato.Cli.Deployment;

/// <summary>Bounded unframed serial output between validated deployment frames.</summary>
internal sealed class SerialDiagnosticBuffer(int capacity = 16384)
{
	private readonly byte[] buffer = new byte[capacity];
	private readonly Lock gate = new();
	private int write;
	private int count;
	private int matched;

	public bool Scan(byte value, ReadOnlySpan<byte> magic)
	{
		lock (gate)
		{
			if (value == magic[matched])
			{
				if (++matched != magic.Length)
					return false;

				matched = 0;

				return true;
			}

			foreach (var previous in magic[..matched])
				Append(previous);

			matched = value == magic[0] ? 1 : 0;
			if (matched == 0)
				Append(value);

			return false;
		}
	}

	private void Append(byte value)
	{
		buffer[write] = value;
		write = (write + 1) % buffer.Length;
		count = Math.Min(count + 1, buffer.Length);
	}

	public string Drain()
	{
		lock (gate)
		{
			var text = new StringBuilder(count);
			var start = (write + buffer.Length - count) % buffer.Length;

			for (var i = 0; i < count; i++)
			{
				var value = buffer[(start + i) % buffer.Length];
				if (value is 9 or 10 or 13 or >= 32 and <= 126)
					text.Append((char)value);
			}

			Reset();

			return text.ToString().Trim();
		}
	}

	public void Clear()
	{
		lock (gate)
			Reset();
	}

	private void Reset()
	{
		count = 0;
		write = 0;
		matched = 0;
	}
}
