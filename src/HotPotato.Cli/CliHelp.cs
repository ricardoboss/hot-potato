using System.CommandLine;
using Spectre.Console;

namespace HotPotato.Cli;

internal static class CliHelp
{
	public static int Show(ParseResult result)
	{
		using var output = new StringWriter();
		var status = result.Invoke(new InvocationConfiguration
		{
			Output = output,
		});
		using var reader = new StringReader(output.ToString());

		while (reader.ReadLine() is { } line)
		{
			if (line.Length > 0 && !char.IsWhiteSpace(line[0]) && line.EndsWith(':'))
			{
				AnsiConsole.MarkupLine($"[bold aqua]{Markup.Escape(line)}[/]");

				continue;
			}

			var content = line.TrimStart();
			var separator = content.IndexOf("  ", StringComparison.Ordinal);

			if (separator > 0)
			{
				var indent = line.Length - content.Length;
				AnsiConsole.MarkupLine(
					$"{Markup.Escape(line[..indent])}[aqua]{Markup.Escape(content[..separator])}[/]" +
					$"{Markup.Escape(content[separator..])}");
			}
			else
				AnsiConsole.WriteLine(line);
		}

		return status;
	}
}
