using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace HotPotato.Cli.LanguageServer;

internal sealed class MessageTransport(Stream input, Stream output)
{
	private const string ContentLengthHeader = "Content-Length:";
	private const string HeaderTerminator = "\r\n\r\n";
	private const int MaxHeaderBytes = 8 * 1024;
	private const int MaxBodyBytes = 16 * 1024 * 1024;
	private readonly BufferedStream reader = new(input);

	public JsonDocument? Read()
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

		var lengthHeader = header.ToString()
			.Split("\r\n")
			.FirstOrDefault(line => line.StartsWith(ContentLengthHeader, StringComparison.OrdinalIgnoreCase));

		if (lengthHeader is null ||
		    !int.TryParse(lengthHeader[ContentLengthHeader.Length..],
			    NumberStyles.Integer,
			    CultureInfo.InvariantCulture,
			    out var length) ||
		    length < 0 ||
		    length > MaxBodyBytes)
			throw new InvalidDataException("Invalid language-server Content-Length.");

		var body = new byte[length];
		reader.ReadExactly(body);

		return JsonDocument.Parse(body);
	}

	public void Send(Action<Utf8JsonWriter> write)
	{
		var buffer = new ArrayBufferWriter<byte>();
		using (var json = new Utf8JsonWriter(buffer))
			write(json);

		output.Write(Encoding.ASCII.GetBytes($"{ContentLengthHeader} {buffer.WrittenCount}{HeaderTerminator}"));
		output.Write(buffer.WrittenSpan);
		output.Flush();
	}
}
