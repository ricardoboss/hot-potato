using HotPotato.Compiler;
using HotPotato.Projects;

namespace HotPotato.Cli;

internal static class SdkInfo
{
	public static void List()
	{
		foreach (var sdk in ProjectResolver.AvailableSdks)
			Console.WriteLine($"{sdk.Version}  {sdk.Location ?? "(embedded)"}");
	}

	public static void Write(
		string? projectPath,
		string? selectedToolchainVersion = null,
		string? selectedToolchainDirectory = null)
	{
		var installed = ProjectResolver.AvailableSdks;
		Console.WriteLine($"Available SDKs: {string.Join(", ", installed.Select(sdk => sdk.Version).Distinct())}");

		var selectedSdk = selectedToolchainDirectory is null
			? null
			: SdkSnapshot.ReadInstalled(selectedToolchainDirectory);
		if (selectedToolchainVersion is not null && selectedSdk is null)
		{
			Console.WriteLine($"Selected SDK: {selectedToolchainVersion} (embedded legacy SDK)");
			Console.WriteLine("SDK policy: selected legacy toolchain");

			return;
		}

		if (projectPath is null)
		{
			Console.WriteLine($"Selected SDK: {(selectedSdk ?? SdkSnapshot.Bundled).Version}");
			Console.WriteLine("SDK policy: bundled SDK for standalone files");

			return;
		}

		var graph = new ProjectResolver().ReadSnapshot(projectPath);
		Console.WriteLine($"Selected SDK: {graph.Sdk.Version} ({graph.Sdk.Hash})");
		Console.WriteLine($"SDK range: {graph.Root.Sdk}");
		var policy = graph.SdkLocked ? "locked SDK version and hash" : "highest compatible installed SDK";
		Console.WriteLine($"SDK policy: {policy}");
	}
}
