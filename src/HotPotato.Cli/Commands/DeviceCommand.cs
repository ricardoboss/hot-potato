using System.CommandLine;
using System.Text.Json;
using Spectre.Console;

namespace HotPotato.Cli.Commands;

internal static class DeviceCommand
{
	public static Command Create()
	{
		var command = new Command("device", "Discover and prepare embedded devices");
		var list = new Command("list", "List connected USB serial board candidates without opening them");
		list.SetAction(_ => Execute(() => List(BundledTool.Find("hotpotato-flasher", "runtime/flasher/target/release"))));
		command.Subcommands.Add(list);

		var port = new Option<string>("--port") { Description = "Device serial port", Required = true, };
		port.CompletionSources.Add(CompletionSources.Ports);
		var yes = new Option<bool>("--yes") { Description = "Confirm replacing the selected device firmware", };
		var setup = new Command("setup", "Install the resident runtime on a device");
		setup.Options.Add(port);
		setup.Options.Add(yes);
		setup.SetAction(result => Execute(() => Setup(result.GetValue(port)!, result.GetValue(yes))));
		command.Subcommands.Add(setup);

		return command;
	}

	private static int Execute(Func<int> action)
	{
		try
		{
			return action();
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or JsonException)
		{
			Console.Error.WriteLine(exception.Message);

			return 1;
		}
	}

	private static int Setup(string port, bool yes)
	{
		var tool = BundledTool.Find("hotpotato-flasher", "runtime/flasher/target/release");
		var target = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "targets", "esp32"));
		if (!Directory.Exists(target))
			throw new IOException("The installed ESP32 runtime image was not found. Use an installed toolchain bundle.");

		if (!yes)
		{
			if (Console.IsInputRedirected || !AnsiConsole.Confirm($"Replace firmware on {Markup.Escape(port)}? Back up any existing firmware first.", false))
				return 1;
		}

		using var process = BundledTool.Start(tool, ["flash", port, target]);
		process.WaitForExit();

		return process.ExitCode;
	}

	private static int List(string tool)
	{
		using var process = BundledTool.Start(tool, ["list"], captureOutput: true);
		var output = process.StandardOutput.ReadToEnd();
		process.WaitForExit();
		if (process.ExitCode != 0)
			return process.ExitCode;

		using var data = JsonDocument.Parse(output);
		var table = new Table().AddColumns("Port", "VID", "PID", "USB device", "ESP candidate");
		foreach (var item in data.RootElement.EnumerateArray())
		{
			var port = item.GetProperty("port").GetString() ?? "";
			var vid = item.GetProperty("vid").GetUInt16();
			var pid = item.GetProperty("pid").GetUInt16();
			var product = item.GetProperty("product").GetString() ?? "";
			var manufacturer = item.GetProperty("manufacturer").GetString() ?? "";
			var candidate = item.GetProperty("candidate").GetBoolean();
			table.AddRow(Markup.Escape(port), $"{vid:X4}", $"{pid:X4}", Markup.Escape($"{manufacturer} {product}".Trim()), candidate ? "yes" : "unknown");
		}

		AnsiConsole.Write(table);
		AnsiConsole.WriteLine("USB IDs identify serial adapters, not the connected chip. Device setup verifies the chip before writing.");

		return 0;
	}
}
