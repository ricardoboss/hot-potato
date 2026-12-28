namespace HotPotato.Cli.Deployment;

internal sealed record DeviceNotice(
	string Message,
	bool Disconnected = false,
	TaskCompletionSource? Sent = null,
	bool Diagnostic = false);
