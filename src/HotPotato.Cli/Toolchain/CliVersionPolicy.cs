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

	public IEnumerable<InstalledCli> Selectable(IEnumerable<InstalledCli> installed)
	{
		var requested = Requested;
		var candidates = installed.Where(candidate => AllowPrerelease || !candidate.Version.IsPrerelease ||
		                                              IsExact(candidate.Version));
		if (requested is null)
			return Latest(candidates);

		var compatible = candidates.Where(candidate => candidate.Version.ComparePrecedenceTo(requested) >= 0);
		var exact = Latest(compatible.Where(candidate => IsExact(candidate.Version)));
		var sameMinor = compatible.Where(candidate =>
			candidate.Version.Major == requested.Major && candidate.Version.Minor == requested.Minor);
		var sameMajor = compatible.Where(candidate => candidate.Version.Major == requested.Major);

		return RollForward switch
		{
			RollForward.Disable => exact,
			RollForward.Patch => exact.Concat(Latest(sameMinor)),
			RollForward.Minor => ClosestMinor(sameMajor),
			RollForward.Major => ClosestMinor(compatible),
			RollForward.LatestPatch => Latest(sameMinor),
			RollForward.LatestMinor => Latest(sameMajor),
			RollForward.LatestMajor => Latest(compatible),
			_ => throw new InvalidOperationException("Unknown CLI roll-forward policy."),
		};
	}

	private bool IsExact(SemVersion version) => Requested is { } requested &&
	                                            version.ComparePrecedenceTo(requested) == 0 &&
	                                            (requested.Metadata.Length == 0 || version.Equals(requested));

	private static IOrderedEnumerable<InstalledCli> Latest(IEnumerable<InstalledCli> versions) =>
		versions.OrderByDescending(candidate => candidate.Version, SemVersion.PrecedenceComparer)
			.ThenByDescending(candidate => candidate.Version.ToString(), StringComparer.Ordinal);

	private static IOrderedEnumerable<InstalledCli> ClosestMinor(IEnumerable<InstalledCli> versions) =>
		versions.OrderBy(candidate => candidate.Version.Major)
			.ThenBy(candidate => candidate.Version.Minor)
			.ThenByDescending(candidate => candidate.Version, SemVersion.PrecedenceComparer)
			.ThenByDescending(candidate => candidate.Version.ToString(), StringComparer.Ordinal);

	public override string ToString()
	{
		var rollForward = RollForward.ToString();
		var mode = char.ToLowerInvariant(rollForward[0]) + rollForward[1..];

		return $"cli={Requested?.ToString() ?? "(unversioned)"}, roll-forward={mode}, " +
		       $"allow-prerelease={AllowPrerelease.ToString().ToLowerInvariant()}";
	}
}
