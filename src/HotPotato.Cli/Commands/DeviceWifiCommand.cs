using System.CommandLine;
using System.Security.Cryptography;
using HotPotato.Cli.Deployment;
using Spectre.Console;

namespace HotPotato.Cli.Commands;

internal static class DeviceWifiCommand
{
	public static Command Create()
	{
		var command = new Command("wifi", "Manage the device-owned Wi-Fi configuration");
		command.Subcommands.Add(Action("configure", "Provision Wi-Fi credentials", Configure));
		command.Subcommands.Add(Action("status",
			"Report Wi-Fi connection status",
			session =>
			{
				CliFeedback.Success(session.WifiStatus());

				return 0;
			}));
		command.Subcommands.Add(Action("forget", "Remove saved Wi-Fi credentials", Forget));

		return command;
	}

	private static Command Action(string name, string description, Func<DeviceSession, int> execute)
	{
		var command = new Command(name, description);
		var port = DeviceDiscovery.PortOption();
		var trace = new Option<bool>("--trace-protocol")
		{
			Description = "Print decoded protocol requests and responses",
		};
		command.Options.Add(port);
		command.Options.Add(trace);
		command.SetAction(result => DeviceCommand.Execute(() =>
		{
			using var session = new DeviceSession(DeviceDiscovery.SelectPort(result.GetValue(port)),
				result.GetValue(trace));

			return execute(session);
		}));

		return command;
	}

	private static int Configure(DeviceSession session)
	{
		if (Console.IsInputRedirected || Console.IsOutputRedirected)
			throw new InvalidOperationException("Use an interactive terminal to provision Wi-Fi credentials.");

		AnsiConsole.MarkupLine("[yellow]Credentials are saved in unencrypted device flash.[/]");
		var ssid = AnsiConsole.Ask<string>("Wi-Fi SSID:");
		var password = AnsiConsole.Prompt(new TextPrompt<string>("Wi-Fi password:").Secret());
		var payload = WifiProtocol.Encode(ssid, password);

		try
		{
			CliFeedback.Success(session.ConfigureWifi(payload));

			return 0;
		}
		finally
		{
			CryptographicOperations.ZeroMemory(payload);
		}
	}

	private static int Forget(DeviceSession session)
	{
		if (Console.IsInputRedirected ||
		    !AnsiConsole.Confirm("Remove the saved Wi-Fi credentials from this device?", false))
			return 1;

		CliFeedback.Success(session.ForgetWifi());

		return 0;
	}
}
