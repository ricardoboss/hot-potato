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
		var wait = new Option<bool>("--wait")
		{
			Description = "Wait up to 30 seconds for Wi-Fi to connect",
		};
		var configure = Action("configure", "Provision Wi-Fi credentials",
			(session, result) => Configure(session, result.GetValue(wait)));
		configure.Options.Add(wait);
		command.Subcommands.Add(configure);
		command.Subcommands.Add(Action("status",
			"Report Wi-Fi connection status",
			(session, _) =>
			{
				CliFeedback.Success(session.WifiStatus());

				return 0;
			}));
		command.Subcommands.Add(Action("forget", "Remove saved Wi-Fi credentials", (session, _) => Forget(session)));

		return command;
	}

	private static Command Action(string name, string description, Func<DeviceSession, ParseResult, int> execute)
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

			return execute(session, result);
		}));

		return command;
	}

	private static int Configure(DeviceSession session, bool wait)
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
		}
		finally
		{
			CryptographicOperations.ZeroMemory(payload);
		}

		if (wait)
			CliFeedback.Success(WifiProtocol.WaitForConnection(session.WifiStatus, TimeSpan.FromSeconds(30), Thread.Sleep));

		return 0;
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
