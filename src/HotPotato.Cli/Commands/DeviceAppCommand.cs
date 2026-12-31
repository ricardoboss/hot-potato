using System.CommandLine;
using HotPotato.Cli.Deployment;

namespace HotPotato.Cli.Commands;

internal static class DeviceAppCommand
{
	public static Command Create()
	{
		var command = new Command("app", "Inspect the installed application");
		var status = new Command("status", "Show the installed and running app fingerprints");
		var port = DeviceDiscovery.PortOption();
		var trace = new Option<bool>("--trace-protocol")
		{
			Description = "Print decoded protocol requests and responses",
		};
		status.Options.Add(port);
		status.Options.Add(trace);
		status.SetAction(result => DeviceCommand.Execute(() =>
		{
			using var deployment = new DeviceSession(DeviceDiscovery.SelectPort(result.GetValue(port)),
				result.GetValue(trace));
			Console.WriteLine(deployment.InstalledStatus());

			return 0;
		}));
		command.Subcommands.Add(status);

		return command;
	}
}
