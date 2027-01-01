using HotPotato.Cli;
using HotPotato.Cli.Toolchain;
using HotPotato.Projects;
using System.Text;

Console.OutputEncoding = Encoding.UTF8;
CliConsole.ConfigureStandardOutput();

var root = CliApplication.Create();

if (args is ["__complete", var text])
{
	var completion = root.Parse(text);
	if (CliSelector.TryDispatch(completion, args, out var completionExit))
		return completionExit;

	foreach (var item in completion.GetCompletions(text.Length))
		Console.WriteLine(item.InsertText);

	return 0;
}

var originalArguments = args;
if (args is ["help", .. var topics])
	args = [.. topics, "--help"];

var result = root.Parse(args);
if (args is ["--check-for-updates"])
	return await UpdateCommand.Check(result, force: true);

if (CliSelector.TryDispatch(result, originalArguments, out var exitCode))
	return await UpdateCommand.AfterCommand(result, args, exitCode);

if (args is ["--info"])
	return 0;

if (args is ["--list-sdks"] or ["--list-clis"])
{
	try
	{
		if (args is ["--list-clis"])
			CliInfo.List();
		else
			SdkInfo.List();

		return 0;
	}
	catch (ProjectException exception)
	{
		CliFeedback.Error(exception.Message);

		return 1;
	}
}

if (!Console.IsOutputRedirected && args.Any(argument => argument is "--help" or "-h" or "-?" or "/h" or "/?"))
	return CliHelp.Show(result);

return await UpdateCommand.AfterCommand(result, args, result.Invoke());
