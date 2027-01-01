using HotPotato.Compiler;
using HotPotato.Projects;

namespace HotPotato.Cli;

internal sealed record SdkInfo(string Version, string Selection, string? Range, string? LockFile)
{
	public static void List()
	{
		foreach (var sdk in ProjectResolver.AvailableSdks)
			Console.WriteLine($"{sdk.Version}  {sdk.Location ?? "(embedded)"}");
	}

	public static SdkInfo Resolve(string? projectPath, string? toolchainVersion, string? toolchainDirectory)
	{
		var selectedSdk = toolchainDirectory is null ? null : SdkSnapshot.ReadInstalled(toolchainDirectory);
		if (toolchainVersion is not null && selectedSdk is null)
			return new(toolchainVersion, "Legacy", null, null);

		if (projectPath is null)
		{
			var sdk = selectedSdk ?? SdkSnapshot.Bundled;

			return new(sdk.Version, "Bundled", null, null);
		}

		var manifest = ProjectManifest.Load(projectPath);
		var graph = new ProjectResolver(compilerVersion: toolchainVersion).ReadSnapshot(projectPath);
		var selection = graph.SdkLocked ? "Locked" : "Latest compatible";

		return new(graph.Sdk.Version, selection, manifest.Sdk, graph.SdkLockSource);
	}
}
