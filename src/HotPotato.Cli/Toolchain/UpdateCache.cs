namespace HotPotato.Cli.Toolchain;

internal sealed record UpdateCache
{
	public DateTimeOffset CheckedAt { get; init; }
	public string? Stable { get; init; }
	public string? Prerelease { get; init; }
	public string[] Notified { get; init; } = [];
}
