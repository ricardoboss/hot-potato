using System.CommandLine.Completions;
using System.IO.Ports;

namespace HotPotato.Cli;

internal static class CompletionSources
{
	public static IEnumerable<string> Ports(CompletionContext context) => SerialPort.GetPortNames().Where(port => port.StartsWith(context.WordToComplete ?? "", StringComparison.OrdinalIgnoreCase)).Order();

	public static IEnumerable<string> Paths(CompletionContext context)
	{
		var word = context.WordToComplete ?? "";
		var prefix = word.Trim('"', '\'');
		var separator = prefix.LastIndexOfAny([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar]);
		var directory = separator < 0 ? "" : prefix[..(separator + 1)];
		var name = prefix[(separator + 1)..];
		try
		{
			return Directory.EnumerateFileSystemEntries(directory.Length == 0 ? "." : directory)
				.Where(path => Path.GetFileName(path).StartsWith(name, StringComparison.OrdinalIgnoreCase))
				.Select(path => directory + Path.GetFileName(path) + (Directory.Exists(path) ? (separator < 0 ? Path.DirectorySeparatorChar : prefix[separator]) : ""))
				.Order().ToArray();
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
		{
			return [];
		}
	}
}
