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

return root.Parse(args).Invoke();
