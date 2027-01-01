using System.Text.Json;
using HotPotato.Compiler;
using Semver;

namespace HotPotato.Projects;

internal static class InstalledSdks
{
	public static IReadOnlyList<SdkSnapshot> Read(string? versionsDirectory, string? sdkVersion)
	{
		if (sdkVersion is not null)
			return [SdkSnapshot.Bundled.WithVersion(sdkVersion)];

		versionsDirectory ??= LocateVersions();
		if (versionsDirectory is null)
			return [SdkSnapshot.Bundled];

		try
		{
			var standalone = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(versionsDirectory))!, "sdks");
			string[] roots = [versionsDirectory, standalone];
			var installed = roots
				.Where(Directory.Exists)
				.SelectMany(Directory.EnumerateDirectories)
				.Where(directory => !Path.GetFileName(directory).StartsWith('.'))
				.Select(SdkSnapshot.ReadInstalled)
				.OfType<SdkSnapshot>()
				.ToList();

			if (installed.Any(sdk => !SemVersion.TryParse(sdk.Version, SemVersionStyles.Strict, out _)))
				throw new ProjectException("Installed SDK snapshot contains an invalid semantic version.");

			return [.. installed.OrderByDescending(sdk => SemVersion.Parse(sdk.Version, SemVersionStyles.Strict),
				SemVersion.PrecedenceComparer).ThenBy(sdk => sdk.Location, StringComparer.Ordinal)];
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
		                                  or JsonException or InvalidDataException or InvalidOperationException
		                                  or ArgumentException
		                                  or KeyNotFoundException)
		{
			throw new ProjectException($"Cannot read installed SDKs: {exception.Message}");
		}
	}

	public static (SdkSnapshot Snapshot, bool Locked) Select(
		IReadOnlyList<SdkSnapshot> installed,
		IReadOnlyList<(ProjectManifest Manifest, string Chain)> projects,
		LockedSdk? locked,
		string compilerVersion)
	{
		if (locked is not null)
		{
			var selected = installed.FirstOrDefault(snapshot =>
				snapshot.Version == locked.Version && snapshot.Hash == locked.Hash);
			if (selected is null)
				throw new ProjectException($"Locked SDK {locked.Version} ({locked.Hash}) is not installed. " +
				                           "Install the matching SDK or toolchain bundle, or run hotpotato restore --update.");

			var version = SemVersion.Parse(selected.Version, SemVersionStyles.Strict);
			if (projects.All(project => project.Manifest.SdkRange.Contains(version)))
			{
				if (selected.CompilerCompatibilityError(compilerVersion) is { } incompatibility)
					throw new ProjectException(incompatibility + " Select a compatible CLI or run hotpotato restore --update.");

				return (selected, true);
			}
		}

		var candidates = installed
			.Select(snapshot =>
				(Snapshot: snapshot, Version: SemVersion.Parse(snapshot.Version, SemVersionStyles.Strict)))
			.Where(candidate => projects.All(project => project.Manifest.SdkRange.Contains(candidate.Version)))
			.OrderByDescending(candidate => candidate.Version, SemVersion.PrecedenceComparer)
			.ToList();
		if (candidates is [])
			throw new ProjectException("No installed SDK satisfies " +
			                           string.Join("; ", projects.Select(project =>
				                           $"{project.Chain}: {project.Manifest.Sdk}")) +
			                           $". Installed SDKs: {string.Join(", ", installed.Select(sdk => sdk.Version))}.");

		var selectedCandidate = candidates.FirstOrDefault(candidate =>
			candidate.Snapshot.CompilerCompatibilityError(compilerVersion) is null);
		if (selectedCandidate.Snapshot is null)
			throw new ProjectException("No installed SDK satisfying the project requirements supports the selected compiler. " +
			                           string.Join(" ", candidates.Select(candidate =>
				                           candidate.Snapshot.CompilerCompatibilityError(compilerVersion))));
		if (candidates.Any(candidate => candidate.Version.ComparePrecedenceTo(selectedCandidate.Version) == 0 &&
		                                candidate.Snapshot.Hash != selectedCandidate.Snapshot.Hash))
			throw new ProjectException($"Installed SDK {selectedCandidate.Version} has conflicting contents.");

		return (selectedCandidate.Snapshot, false);
	}

	private static string? LocateVersions()
	{
		var toolchain = Directory.GetParent(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
		if (toolchain is null)
			return null;

		var parent = toolchain.Parent;
		if (parent?.Name == "versions")
			return parent.FullName;

		var versions = Path.Combine(toolchain.FullName, "versions");
		if (Directory.Exists(versions) || Directory.Exists(Path.Combine(toolchain.FullName, "sdks")))
			return versions;

		versions = parent is null ? null : Path.Combine(parent.FullName, "versions");

		return parent is not null &&
		       (Directory.Exists(versions) || Directory.Exists(Path.Combine(parent.FullName, "sdks")))
			? versions
			: null;
	}
}
