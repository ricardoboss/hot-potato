using System.CommandLine;
using System.Text.Json;
using Spectre.Console;

namespace HotPotato.Cli;

internal static class DeviceDiscovery
{
	public static Option<string?> PortOption()
	{
		var option = new Option<string?>("--port")
		{
			Description = "Select a serial port explicitly (otherwise discover devices)",
		};
		option.CompletionSources.Add(CompletionSources.Ports);

		return option;
	}

	public static IReadOnlyList<DeviceCandidate> Discover()
	{
		var tool = BundledTool.Find("hotpotato-flasher", "runtime/flasher/target/release");
		using var process = BundledTool.Start(tool, ["list"], captureOutput: true);
		var output = process.StandardOutput.ReadToEnd();
		process.WaitForExit();

		if (process.ExitCode != 0)
			throw new IOException("Device discovery failed.");

		using var data = JsonDocument.Parse(output);

		return
		[
			.. data.RootElement.EnumerateArray()
				.Select(item => new DeviceCandidate(
					item.GetProperty("port").GetString() ?? "",
					item.GetProperty("vid").GetUInt16(),
					item.GetProperty("pid").GetUInt16(),
					$"{item.GetProperty("manufacturer").GetString()} {item.GetProperty("product").GetString()}".Trim(),
					item.GetProperty("candidate").GetBoolean()))
		];
	}

	public static string SelectPort(string? port) =>
		port ?? SelectPort(Discover(), Console.IsInputRedirected || Console.IsOutputRedirected ? null : Prompt);

	internal static string SelectPort(IEnumerable<DeviceCandidate> devices,
		Func<IReadOnlyList<DeviceCandidate>, DeviceCandidate>? select)
	{
		var candidates = devices.Where(device => device.Recognized).ToArray();

		if (candidates.Length == 0)
			throw new IOException(
				"No supported USB serial device detected. Run hotpotato device list or specify --port.");

		if (candidates.Length == 1)
			return candidates[0].Port;

		if (select is null)
			throw new IOException(
				$"Multiple devices detected: {string.Join(", ", candidates.Select(device => device.Port))}. " +
				"Specify --port.");

		return select(candidates).Port;
	}

	private static DeviceCandidate Prompt(IReadOnlyList<DeviceCandidate> candidates) =>
		AnsiConsole.Prompt(new SelectionPrompt<DeviceCandidate>()
			.Title("Select a device:")
			.UseConverter(device => Markup.Escape(device.Label))
			.AddChoices(candidates));
}
