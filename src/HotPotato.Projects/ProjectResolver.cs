using System.Reflection;
using Semver;
using Tomlyn;

namespace HotPotato.Projects;

public sealed class ProjectResolver(string? cacheDirectory = null, string? sdkVersion = null)
{
	private static readonly StringComparer PathComparer =
		OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
	internal static string CurrentSdkVersion =>
		typeof(ProjectResolver).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
			?.InformationalVersion ?? throw new InvalidOperationException("SDK version unavailable.");

	private readonly SemVersion activeSdk = SemVersion.Parse(sdkVersion ?? CurrentSdkVersion, SemVersionStyles.Strict);
	private readonly GitDependencyCache cache = new(cacheDirectory ??
	                                                Path.Combine(
		                                                Environment.GetFolderPath(Environment.SpecialFolder
			                                                .LocalApplicationData),
		                                                "HotPotato",
		                                                "cache",
		                                                "git"));

	public ProjectGraph Restore(string path, bool update = false) =>
		Resolve(ProjectManifest.Load(path), update, snapshot: false);

	public ProjectGraph ReadSnapshot(string path) =>
		Resolve(ProjectManifest.Load(path), update: false, snapshot: true);

	internal ProjectGraph Restore(ProjectManifest root, Action validated) =>
		Resolve(root, update: false, snapshot: false, validated);

	private ProjectGraph Resolve(ProjectManifest root, bool update, bool snapshot, Action? validated = null)
	{
		var lockPath = Path.Combine(root.Directory, ProjectManifest.LockFileName);
		var previous = ReadLock(lockPath);
		var locked = previous.Git.ToDictionary(entry => (entry.Repository, entry.Reference));
		var used = new Dictionary<(string Repository, string Reference), LockedGitDependency>();
		var overrides = ProjectManifest.LoadOverrides(Path.Combine(root.Directory, ProjectManifest.OverrideFileName));
		if (overrides.Count != 0)
			foreach (var entry in ReadLock(Path.Combine(root.Directory, "build", "override.lock")).Git)
				_ = locked.TryAdd((entry.Repository, entry.Reference), entry);
		var projects = new Dictionary<string, (ResolvedProject Project, string Chain)>(StringComparer.Ordinal);
		var visiting = new HashSet<string>(StringComparer.Ordinal);
		var ordered = new List<ResolvedProject>();

		Visit(root, root.Name, null);
		if (snapshot)
			return new(root, ordered);

		var current = new LockDocument
		{
			Git =
			[
				.. used.Values.OrderBy(entry => entry.Repository, StringComparer.Ordinal)
					.ThenBy(entry => entry.Reference, StringComparer.Ordinal)
			],
		};

		validated?.Invoke();
		if (overrides.Count != 0)
		{
			var directory = Path.Combine(root.Directory, "build");
			Directory.CreateDirectory(directory);
			WriteLock(Path.Combine(directory, "override.lock"), current);
		}
		else if (!previous.Git.SequenceEqual(current.Git) || !File.Exists(lockPath))
			WriteLock(lockPath, current);

		return new(root, ordered);

		void Visit(ProjectManifest manifest, string chain, string? cachedRoot)
		{
			if (!manifest.SdkRange.Contains(activeSdk))
				throw new ProjectException(
					$"{manifest.File}: project '{manifest.Name}' requires Hot Potato SDK {manifest.Sdk}, " +
					$"but the active SDK is {activeSdk}. ({chain})");

			if (visiting.Contains(manifest.Name))
				throw new ProjectException($"Cyclic project dependency: {chain}");

			if (projects.TryGetValue(manifest.Name, out var existing))
			{
				if (!PathComparer.Equals(existing.Project.Manifest.File, manifest.File))
					throw new ProjectException(
						$"Conflicting dependency '{manifest.Name}': {existing.Chain} " +
						$"({existing.Project.Manifest.File}) and {chain} ({manifest.File}).");

				return;
			}

			visiting.Add(manifest.Name);
			var names = new HashSet<string>(StringComparer.Ordinal);

			foreach (var (name, original) in manifest.Dependencies.OrderBy(pair => pair.Key, StringComparer.Ordinal))
			{
				var overridden = overrides.TryGetValue(name, out var replacement);
				var dependency = overridden ? replacement! : original;
				var referencingDirectory = overridden ? root.Directory : manifest.Directory;
				string directory;
				string? dependencyCache = null;

				if (dependency.Path is { } local)
				{
					directory = Path.GetFullPath(local, referencingDirectory);

					if (cachedRoot is not null && !overridden)
					{
						_ = ProjectManifest.ResolveInside(cachedRoot, directory);
						dependencyCache = cachedRoot;
					}
				}
				else
				{
					var repository = dependency.Git!;
					if (repository.StartsWith('.') || Path.IsPathRooted(repository))
						repository = Path.GetFullPath(repository, referencingDirectory);

					var key = (repository, dependency.Reference);
					var commit = used.TryGetValue(key, out var already) ? already.Commit :
						!update && locked.TryGetValue(key, out var prior) ? prior.Commit : null;
					if (snapshot)
					{
						if (commit is null)
							throw new ProjectException(
								$"{manifest.File}: Git dependency '{name}' is not locked. Run hotpotato restore.");

						dependencyCache = cache.ReadSnapshot(repository, commit);
						used[key] = new(repository, dependency.Reference, commit);
					}
					else
					{
						dependencyCache = cache.Resolve(repository, dependency.Reference, commit, out var resolved);
						used[key] = new(repository, dependency.Reference, resolved);
					}
					directory = ProjectManifest.ResolveInside(dependencyCache, dependency.Subdir ?? ".");
				}

				var child = ProjectManifest.Load(directory);

				if (child.Name != name)
					throw new ProjectException($"{manifest.File}: dependency '{name}' names project '{child.Name}'.");
				if (child.IsApplication)
					throw new ProjectException($"{manifest.File}: dependency '{name}' must be a library.");

				names.Add(child.Name);
				Visit(child, $"{chain} -> {child.Name}", dependencyCache);
			}

			visiting.Remove(manifest.Name);
			var result = new ResolvedProject(manifest, names, cachedRoot is not null);
			projects.Add(manifest.Name, (result, chain));
			ordered.Add(result);
		}
	}

	private static LockDocument ReadLock(string path)
	{
		if (!File.Exists(path))
			return new();

		try
		{
			var result = TomlSerializer.Deserialize(File.ReadAllText(path), ProjectTomlContext.Default.LockDocument) ??
			             new();

			if (result.Git.Any(entry => entry.Commit.Length is not (40 or 64) || !entry.Commit.All(Uri.IsHexDigit)) ||
			    result.Git.Select(entry => (entry.Repository, entry.Reference)).Distinct().Count() != result.Git.Count)
				throw new ProjectException($"{path}: invalid Git lock entries.");

			return result;
		}
		catch (TomlException exception)
		{
			throw new ProjectException($"{path}: {exception.Message}");
		}
	}

	private static void WriteLock(string path, LockDocument current)
	{
		var temporary = $"{path}.{Guid.NewGuid():N}.tmp";

		try
		{
			File.WriteAllText(temporary, TomlSerializer.Serialize(current, ProjectTomlContext.Default.LockDocument));
			File.Move(temporary, path, overwrite: true);
		}
		finally
		{
			if (File.Exists(temporary))
				File.Delete(temporary);
		}
	}
}
