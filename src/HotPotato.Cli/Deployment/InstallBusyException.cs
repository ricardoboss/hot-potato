namespace HotPotato.Cli.Deployment;

internal sealed class InstallBusyException(string message) : IOException(message);
