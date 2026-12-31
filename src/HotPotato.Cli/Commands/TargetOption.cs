using System.CommandLine;
using HotPotato.Projects;

namespace HotPotato.Cli.Commands;

internal static class TargetOption
{
	public static Option<string?> Create()
	{
		var option = new Option<string?>("--target")
		{
			Description = "Target board (defaults to the project target, if specified)",
		};
		option.CompletionSources.Add(_ => ProjectResolver.AvailableTargets);

		return option;
	}
}
