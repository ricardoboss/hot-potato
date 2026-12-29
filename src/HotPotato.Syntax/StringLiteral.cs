using System.Globalization;
using System.Text;

namespace HotPotato.Syntax;

public static class StringLiteral
{
	public static string Decode(string literal)
	{
		var content = literal.AsSpan(1, literal.Length - 2);
		var decoded = new StringBuilder(content.Length);

		for (var offset = 0; offset < content.Length; offset++)
		{
			if (content[offset] != '\\')
			{
				decoded.Append(content[offset]);

				continue;
			}

			var escape = content[offset..];

			if (!LiteralValidator.TryEscape(escape, out var length, out var message))
				throw new ArgumentException(message, nameof(literal));

			if (escape[1] is 'u' or 'U')
			{
				var scalar = int.Parse(escape[2..length], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
				decoded.Append(new Rune(scalar).ToString());
			}
			else
				decoded.Append(escape[1] switch
				{
					'0' => '\0',
					'a' => '\a',
					'b' => '\b',
					'e' => '\u001b',
					'f' => '\f',
					'n' => '\n',
					'r' => '\r',
					't' => '\t',
					'v' => '\v',
					_ => escape[1],
				});

			offset += length - 1;
		}

		return decoded.ToString();
	}
}
