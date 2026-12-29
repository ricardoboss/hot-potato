using System.CommandLine;
using HotPotato.Compiler;

namespace HotPotato.Cli.Commands;

internal static class TargetOption
{
	public static Option<string?> Create()
	{
		var option = new Option<string?>("--target")
		{
			Description = "Target board (defaults to the project target, if specified)",
		};
		option.AcceptOnlyFromAmong([.. TargetManifest.Ids]);

		return option;
	}
}
