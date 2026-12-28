namespace HotPotato.Cli.Deployment;

internal sealed record SessionRequest(
	Guid Origin,
	byte Operation,
	byte[] Payload,
	Action<string, string, string, long?>? Trace,
	TaskCompletionSource<string> Completion);
