namespace HotPotato.Cli.Tests;

internal sealed class UpdateTestClock(DateTimeOffset now) : TimeProvider
{
	public DateTimeOffset Now { get; set; } = now;

	public override DateTimeOffset GetUtcNow() => Now;
}
