namespace HotPotato.Cli.Deployment;

internal sealed class DeploymentBusyException(string message) : IOException(message);
