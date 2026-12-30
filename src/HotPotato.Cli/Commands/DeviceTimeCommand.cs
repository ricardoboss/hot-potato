using System.CommandLine;
using HotPotato.Cli.Deployment;

namespace HotPotato.Cli.Commands;

internal static class DeviceTimeCommand
{
	public static Command Create()
	{
		var command = new Command("time", "Manage the device clock and NTP synchronization");
		var server = new Argument<string>("server") { Description = "NTP server hostname or IPv4 address" };
		var configure = Action("configure", "Set the device NTP server",
			(session, result) => session.ConfigureTime(TimeProtocol.Encode(result.GetValue(server)!)));
		configure.Arguments.Add(server);
		command.Subcommands.Add(configure);

		var offset = new Argument<string>("offset") { Description = "Local UTC offset (±HH:mm)" };
		var setOffset = Action("offset", "Set the device local UTC offset",
			(session, result) => session.ConfigureTimeOffset(TimeProtocol.EncodeOffset(result.GetValue(offset)!)));
		setOffset.Arguments.Add(offset);
		command.Subcommands.Add(setOffset);
		command.Subcommands.Add(Action("status", "Report clock, NTP synchronization and local offset",
			(session, _) => session.TimeStatus()));

		return command;
	}

	private static Command Action(string name, string description, Func<DeviceSession, ParseResult, string> execute)
	{
		var command = new Command(name, description);
		var port = DeviceDiscovery.PortOption();
		var trace = new Option<bool>("--trace-protocol") { Description = "Print decoded protocol requests and responses" };
		command.Options.Add(port);
		command.Options.Add(trace);
		command.SetAction(result => DeviceCommand.Execute(() =>
		{
			using var session = new DeviceSession(DeviceDiscovery.SelectPort(result.GetValue(port)),
				result.GetValue(trace));
			CliFeedback.Success(execute(session, result));

			return 0;
		}));

		return command;
	}
}
