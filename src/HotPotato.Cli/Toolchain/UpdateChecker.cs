using System.Text.Json;
using Semver;

namespace HotPotato.Cli.Toolchain;

internal sealed class UpdateChecker(string directory, HttpClient http, TimeProvider time)
{
	private static readonly TimeSpan cacheLifetime = TimeSpan.FromHours(24);
	private const string releases = "https://api.github.com/repos/ricardoboss/hot-potato/releases";

	public static string ReleaseUrl(string version) => $"https://github.com/ricardoboss/hot-potato/releases/tag/cli/v{version}";

	public async Task<string?> Check(SemVersion installed, bool allowPrerelease, bool force, CancellationToken cancellationToken)
	{
		Directory.CreateDirectory(directory);
		using var updateLock = File.Open(Path.Combine(directory, "updates.lock"), FileMode.OpenOrCreate,
			FileAccess.ReadWrite, FileShare.None);
		var path = Path.Combine(directory, "updates.json");
		var cache = ReadCache(path);
		var now = time.GetUtcNow();
		var refresh = force || cache.CheckedAt > now || now - cache.CheckedAt >= cacheLifetime;
		if (refresh)
		{
			cache = cache with { CheckedAt = now, Stable = null, Prerelease = null, };
			WriteCache(path, cache);
			var (stable, prerelease) = await Fetch(cancellationToken);
			cache = cache with { Stable = stable?.ToString(), Prerelease = prerelease?.ToString(), };
		}

		var candidate = Newest(cache, allowPrerelease);
		if (candidate is null || candidate.ComparePrecedenceTo(installed) <= 0)
		{
			if (refresh)
				WriteCache(path, cache);

			return null;
		}

		var version = candidate.ToString();
		var notified = cache.Notified ?? [];
		var alreadyNotified = notified.Contains(version, StringComparer.Ordinal);
		if (!alreadyNotified)
			cache = cache with { Notified = [.. notified, version], };

		if (refresh || !alreadyNotified)
			WriteCache(path, cache);

		return force || !alreadyNotified ? version : null;
	}

	private async Task<(SemVersion? Stable, SemVersion? Prerelease)> Fetch(CancellationToken cancellationToken)
	{
		SemVersion? stable = null;
		SemVersion? prerelease = null;
		for (var page = 1; ; page++)
		{
			using var response = await http.GetAsync($"{releases}?per_page=100&page={page}", cancellationToken);
			_ = response.EnsureSuccessStatusCode();
			await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
			using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
			foreach (var release in document.RootElement.EnumerateArray())
			{
				if (release.GetProperty("draft").GetBoolean() ||
				    release.GetProperty("tag_name").GetString() is not { } tag ||
				    !tag.StartsWith("cli/v", StringComparison.Ordinal) ||
				    !SemVersion.TryParse(tag["cli/v".Length..], SemVersionStyles.Strict, out var version))
					continue;

				if (version.IsPrerelease || release.GetProperty("prerelease").GetBoolean())
					prerelease = Later(prerelease, version);
				else
					stable = Later(stable, version);
			}

			if (document.RootElement.GetArrayLength() < 100)
				return (stable, prerelease);
		}
	}

	private static SemVersion? Newest(UpdateCache cache, bool allowPrerelease)
	{
		_ = SemVersion.TryParse(cache.Stable, SemVersionStyles.Strict, out var stable);
		return allowPrerelease && SemVersion.TryParse(cache.Prerelease, SemVersionStyles.Strict, out var prerelease)
			? Later(stable, prerelease)
			: stable;
	}

	private static SemVersion Later(SemVersion? previous, SemVersion candidate) =>
		previous is null || candidate.ComparePrecedenceTo(previous) > 0 ? candidate : previous;

	private static UpdateCache ReadCache(string path)
	{
		try
		{
			return File.Exists(path)
				? JsonSerializer.Deserialize(File.ReadAllText(path), UpdateJsonContext.Default.UpdateCache) ?? new()
				: new();
		}
		catch (JsonException)
		{
			return new();
		}
	}

	private static void WriteCache(string path, UpdateCache cache)
	{
		var temporary = path + "." + Guid.NewGuid().ToString("N");
		try
		{
			File.WriteAllText(temporary, JsonSerializer.Serialize(cache, UpdateJsonContext.Default.UpdateCache));
			File.Move(temporary, path, overwrite: true);
		}
		finally
		{
			File.Delete(temporary);
		}
	}
}
