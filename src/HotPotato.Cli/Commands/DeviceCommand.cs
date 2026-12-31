using System.CommandLine;
using System.Text.Json;
using HotPotato.Cli.Deployment;
using Spectre.Console;

namespace HotPotato.Cli.Commands;

internal static class DeviceCommand
{
	public static Command Create()
	{
		var command = new Command("device", "Discover and prepare embedded devices");
		var list = new Command("list", "List connected USB serial board candidates without opening them");
		list.SetAction(_ => Execute(List));
		command.Subcommands.Add(list);

		var port = DeviceDiscovery.PortOption();
		var yes = new Option<bool>("--yes")
		{
			Description = "Confirm replacing the selected device firmware",
		};
		var setup = new Command("setup", "Install the resident runtime on a device");
		setup.Options.Add(port);
		setup.Options.Add(yes);
		setup.SetAction(result => Execute(() => Setup(result.GetValue(port), result.GetValue(yes))));
		command.Subcommands.Add(setup);
		command.Subcommands.Add(DeviceWifiCommand.Create());
		command.Subcommands.Add(DeviceTimeCommand.Create());
		command.Subcommands.Add(DeviceAppCommand.Create());

		return command;
	}

	internal static int Execute(Func<int> action)
	{
		try
		{
			return action();
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
			                                  or InvalidOperationException or JsonException or ArgumentException
			                                  or TimeoutException)
		{
			CliFeedback.Error(exception.Message);

			return 1;
		}
	}

	private static int Setup(string? requestedPort, bool yes)
	{
		var port = DeviceDiscovery.SelectPort(requestedPort);
		using var exclusive = DeviceSession.ReserveExclusive(port);
		var tool = BundledTool.Find("hotpotato-flasher", "runtime/flasher/target/release");
		var target = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "targets", "esp32"));

		if (!Directory.Exists(target))
			throw new IOException(
				"The installed ESP32 runtime image was not found. Use an installed toolchain bundle.");

		if (!yes)
		{
			if (Console.IsInputRedirected ||
			    !AnsiConsole.Confirm($"Replace firmware on {Markup.Escape(port)}? Back up any existing firmware first.",
				    false))
				return 1;
		}

		using var process = BundledTool.Start(tool, ["flash", port, target]);
		process.WaitForExit();

		return process.ExitCode;
	}

	private static int List()
	{
		var table = new Table().AddColumns("[bold]Port[/]",
			"[bold]VID[/]",
			"[bold]PID[/]",
			"[bold]USB device[/]",
			"[bold]ESP candidate[/]");

		foreach (var device in DeviceDiscovery.Discover())
		{
			table.AddRow($"[aqua]{Markup.Escape(device.Port)}[/]",
				$"{device.VendorId:X4}",
				$"{device.ProductId:X4}",
				Markup.Escape(device.Name),
				device.Recognized ? "[green]yes[/]" : "[grey]unknown[/]");
		}

		AnsiConsole.Write(table);

		return 0;
	}
}
