using HotPotato.Projects;
using Semver;

namespace HotPotato.Cli.Toolchain;

internal sealed record CliVersionPolicy(SemVersion? Requested, RollForward RollForward, bool AllowPrerelease)
{
	public static CliVersionPolicy FromSettings(ToolchainSettings settings, string source)
	{
		SemVersion? requested = null;
		if (settings.Cli is not null && !SemVersion.TryParse(settings.Cli, SemVersionStyles.Strict, out requested))
			throw new ProjectException($"{source}: [toolchain].cli must be an exact semantic version.");

		var rollForward = settings.RollForward switch
		{
			null => requested is null ? RollForward.LatestMajor : RollForward.Disable,
			"disable" => RollForward.Disable,
			"patch" => RollForward.Patch,
			"minor" => RollForward.Minor,
			"major" => RollForward.Major,
			"latestPatch" => RollForward.LatestPatch,
			"latestMinor" => RollForward.LatestMinor,
			"latestMajor" => RollForward.LatestMajor,
			_ => throw new ProjectException($"{source}: invalid [toolchain].roll-forward '{settings.RollForward}'."),
		};
		if (requested is null && rollForward != RollForward.LatestMajor)
			throw new ProjectException($"{source}: [toolchain].roll-forward requires a CLI version.");

		return new(requested, rollForward, settings.AllowPrerelease ?? requested?.IsPrerelease ?? false);
	}

	public InstalledCli? Select(IEnumerable<InstalledCli> installed, SemVersion? preferred = null)
	{
		InstalledCli? selected = null;
		foreach (var candidate in installed)
		{
			if (!IsCompatible(candidate.Version))
				continue;

			if (selected is null || Compare(candidate.Version, selected.Version, preferred) > 0)
				selected = candidate;
		}

		return selected;
	}

	private bool IsCompatible(SemVersion version)
	{
		if (!AllowPrerelease && version.IsPrerelease && !IsExact(version))
			return false;

		if (Requested is not { } requested)
			return true;

		if (version.ComparePrecedenceTo(requested) < 0)
			return false;

		return RollForward switch
		{
			RollForward.Disable => IsExact(version),
			RollForward.Patch or RollForward.LatestPatch =>
				version.Major == requested.Major && version.Minor == requested.Minor,
			RollForward.Minor or RollForward.LatestMinor => version.Major == requested.Major,
			RollForward.Major or RollForward.LatestMajor => true,
			_ => throw new InvalidOperationException("Unknown CLI roll-forward policy."),
		};
	}

	private bool IsExact(SemVersion version) => Requested is { } requested &&
	                                            version.ComparePrecedenceTo(requested) == 0 &&
	                                            (requested.Metadata.Length == 0 || version.Equals(requested));

	private int Compare(SemVersion candidate, SemVersion selected, SemVersion? preferred)
	{
		if (RollForward == RollForward.Patch &&
		    IsExact(candidate).CompareTo(IsExact(selected)) is var exact and not 0)
			return exact;

		if (RollForward is RollForward.Minor or RollForward.Major)
		{
			if (selected.Major.CompareTo(candidate.Major) is var major and not 0)
				return major;

			if (selected.Minor.CompareTo(candidate.Minor) is var minor and not 0)
				return minor;
		}

		var precedence = candidate.ComparePrecedenceTo(selected);
		if (precedence != 0)
			return precedence;

		if (IsExact(candidate).CompareTo(IsExact(selected)) is var requestedMatch and not 0)
			return requestedMatch;

		if (preferred is not null &&
		    candidate.Equals(preferred).CompareTo(selected.Equals(preferred)) is var active and not 0)
			return active;

		return StringComparer.Ordinal.Compare(candidate.ToString(), selected.ToString());
	}

	public override string ToString()
	{
		var rollForward = RollForward.ToString();
		var mode = char.ToLowerInvariant(rollForward[0]) + rollForward[1..];

		return $"cli={Requested?.ToString() ?? "(unversioned)"}, roll-forward={mode}, " +
		       $"allow-prerelease={AllowPrerelease.ToString().ToLowerInvariant()}";
	}
}
