using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace HotPotato.Cli.LanguageServer;

internal sealed class MessageTransport(Stream input, Stream output)
{
	private const string ContentLengthHeader = "Content-Length:";
	private const string HeaderTerminator = "\r\n\r\n";
	private const int MaxHeaderBytes = 8 * 1024;
	private const int MaxBodyBytes = 16 * 1024 * 1024;
	private readonly BufferedStream reader = new(input);

	public T? Read<T>(JsonTypeInfo<T> typeInfo) =>
		ReadFrame() is { } frame ? JsonSerializer.Deserialize(frame, typeInfo) : default;

	public JsonDocument? Read() => ReadFrame() is { } frame ? JsonDocument.Parse(frame) : null;

	private byte[]? ReadFrame()
	{
		var header = new StringBuilder();
		while (true)
		{
			var value = reader.ReadByte();
			if (value == -1)
			{
				if (header.Length == 0)
					return null;

				throw new EndOfStreamException("Incomplete language-server header.");
			}

			header.Append((char)value);
			if (header is [.., '\r', '\n', '\r', '\n'])
				break;

			if (header.Length > MaxHeaderBytes)
				throw new InvalidDataException("Language-server header is too large.");
		}

		var lengthHeader = header.ToString().Split("\r\n")
			.FirstOrDefault(line => line.StartsWith(ContentLengthHeader, StringComparison.OrdinalIgnoreCase));
		if (lengthHeader is null || !int.TryParse(lengthHeader[ContentLengthHeader.Length..],
			    NumberStyles.Integer,
			    CultureInfo.InvariantCulture,
			    out var length) || length is < 0 or > MaxBodyBytes)
			throw new InvalidDataException("Invalid language-server Content-Length.");

		var body = new byte[length];
		reader.ReadExactly(body);

		return body;
	}

	public void Send<T>(T message, JsonTypeInfo<T> typeInfo) =>
		Send(JsonSerializer.SerializeToUtf8Bytes(message, typeInfo));

	public void Send(ReadOnlySpan<byte> bytes)
	{
		output.Write(Encoding.ASCII.GetBytes($"{ContentLengthHeader} {bytes.Length}{HeaderTerminator}"));
		output.Write(bytes);
		output.Flush();
	}
}
