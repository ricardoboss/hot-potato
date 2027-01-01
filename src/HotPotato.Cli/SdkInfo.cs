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

	public static void WriteInventory() =>
		Console.WriteLine($"Available SDKs: {string.Join(", ", ProjectResolver.AvailableSdks.Select(sdk => sdk.Version)
			.Distinct())}");

	public static void Write(
		string? projectPath,
		string? selectedToolchainVersion = null,
		string? selectedToolchainDirectory = null)
	{
		WriteInventory();

		var selectedSdk = selectedToolchainDirectory is null
			? null
			: SdkSnapshot.ReadInstalled(selectedToolchainDirectory);
		if (selectedToolchainVersion is not null && selectedSdk is null)
		{
			Console.WriteLine($"Selected SDK: {selectedToolchainVersion} (embedded legacy SDK)");
			Console.WriteLine("SDK policy: selected legacy toolchain");
			Console.WriteLine($"SDK policy source: {selectedToolchainDirectory ?? "(embedded)"}");

			return;
		}

		if (projectPath is null)
		{
			var sdk = selectedSdk ?? SdkSnapshot.Bundled;
			Console.WriteLine($"Selected SDK: {sdk.Version}");
			Console.WriteLine($"SDK compiler range: {sdk.CompilerRange ?? "(unspecified)"}");
			Console.WriteLine("SDK policy: bundled SDK for standalone files");
			Console.WriteLine("SDK policy source: (default)");

			return;
		}

		var manifest = ProjectManifest.Load(projectPath);
		Console.WriteLine($"SDK range: {manifest.Sdk}");
		Console.WriteLine($"SDK range source: {manifest.File}");
		var graph = new ProjectResolver(compilerVersion: selectedToolchainVersion).ReadSnapshot(projectPath);
		Console.WriteLine($"Selected SDK: {graph.Sdk.Version} ({graph.Sdk.Hash})");
		Console.WriteLine($"SDK compiler range: {graph.Sdk.CompilerRange ?? "(unspecified)"}");
		var policy = graph.SdkLocked ? "locked SDK version and hash" : "highest compatible installed SDK";
		Console.WriteLine($"SDK policy: {policy}");
		Console.WriteLine($"SDK policy source: {graph.SdkLockSource ?? manifest.File}");
	}
}
