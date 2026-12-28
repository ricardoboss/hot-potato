using HotPotato.Cli;
using System.Text;

Console.OutputEncoding = Encoding.UTF8;

var root = CliApplication.Create();

if (args is ["__complete", var text])
{
	foreach (var item in root.Parse(text).GetCompletions(text.Length))
		Console.WriteLine(item.InsertText);

	return 0;
}

if (args is ["help", .. var topics])
	args = [.. topics, "--help"];

var result = root.Parse(args);

if (!Console.IsOutputRedirected && args.Any(argument => argument is "--help" or "-h" or "-?" or "/h" or "/?"))
	return CliHelp.Show(result);

return result.Invoke();
