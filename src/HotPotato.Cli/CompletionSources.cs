using System.CommandLine.Completions;
using System.IO.Ports;

namespace HotPotato.Cli;

internal static class CompletionSources
{
	public static IEnumerable<string> Ports(CompletionContext context) => context is not TextCompletionContext
		? ["port"]
		: SerialPort.GetPortNames()
			.Where(port => port.StartsWith(context.WordToComplete ?? "", StringComparison.OrdinalIgnoreCase))
			.Order();

	public static IEnumerable<string> SourcePaths(CompletionContext context) => Paths(context, "file", ".hp");

	public static IEnumerable<string> BytecodePaths(CompletionContext context) => Paths(context, "file", ".hpbc");

	public static IEnumerable<string> ProgramPaths(CompletionContext context) =>
		Paths(context, "project-or-file", ".hp", ".hpbc", ".toml");

	public static IEnumerable<string> ProjectPaths(CompletionContext context) => Paths(context, "project", ".toml");

	public static IEnumerable<string> WatchPaths(CompletionContext context) => Paths(context, "project-or-file", ".hp", ".toml");

	private static IEnumerable<string> Paths(CompletionContext context, string placeholder, params string[] extensions)
	{
		if (context is not TextCompletionContext)
			return [placeholder];

		var word = context.WordToComplete ?? "";
		var prefix = word.Trim('"', '\'');
		var separator = prefix.LastIndexOfAny([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar]);
		var directory = separator < 0 ? "" : prefix[..(separator + 1)];
		var name = prefix[(separator + 1)..];

		try
		{
			return
			[
				.. Directory.EnumerateFileSystemEntries(directory.Length == 0 ? "." : directory)
					.Where(path => Path.GetFileName(path).StartsWith(name, StringComparison.OrdinalIgnoreCase) &&
					               (Directory.Exists(path) ||
					                (extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase) &&
					                 (!Path.GetExtension(path).Equals(".toml", StringComparison.OrdinalIgnoreCase) ||
					                  Path.GetFileName(path)
						                  .Equals("hotpotato.toml", StringComparison.OrdinalIgnoreCase)))))
					.Select(path =>
						directory +
						Path.GetFileName(path) +
						(Directory.Exists(path)
							? (separator < 0 ? Path.DirectorySeparatorChar : prefix[separator])
							: ""))
					.Order()
			];
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
		{
			return [];
		}
	}
}
