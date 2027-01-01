using System.CommandLine;
using HotPotato.Cli.Commands;

namespace HotPotato.Cli;

internal static class CliApplication
{
	public static RootCommand Create()
	{
		var root = new RootCommand("Hot Potato development tools");
		root.Options.Add(new Option<bool>("--info")
		{
			Description = "Show the selected toolchain and resolution policy.",
		});
		root.Options.Add(new Option<bool>("--list-clis")
		{
			Description = "List installed CLI versions and locations.",
		});
		root.Options.Add(new Option<bool>("--list-sdks")
		{
			Description = "List installed SDK versions and locations.",
		});
		root.Options.Add(new Option<bool>("--check-for-updates")
		{
			Description = "Check GitHub for newer CLI releases.",
		});
		root.Subcommands.Add(NewCommand.Create());
		root.Subcommands.Add(CompileCommand.Create());
		root.Subcommands.Add(BuildCommand.Create());
		root.Subcommands.Add(RestoreCommand.Create());
		root.Subcommands.Add(PackageCommand.Create());
		root.Subcommands.Add(RunCommand.Create());
		root.Subcommands.Add(DeviceCommand.Create());
		root.Subcommands.Add(UploadCommand.Create());
		root.Subcommands.Add(InstallCommand.Create());
		root.Subcommands.Add(WatchCommand.Create());
		root.Subcommands.Add(InvokeCommand.Create());
		root.Subcommands.Add(FormatCommand.Create());
		root.Subcommands.Add(LanguageServerCommand.Create());
		root.Subcommands.Add(DevCommand.Create());

		return root;
	}
}
